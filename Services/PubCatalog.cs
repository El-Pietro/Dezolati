using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Dezolati.Models;

namespace Dezolati.Services
{
    /// <summary>
    /// Katalog hospod, barů, restaurací a pivních zahrádek z OpenStreetMap.
    /// Hlavně celá ČR v jednom souboru (název, typ, poloha, adresa, otvíračka, web…) – vyrábí ho jednou týdně GitHub Action
    /// (.github/workflows/hospody.yml) a appka si ho stáhne z vydání „katalog“ (obnova po 14 dnech).
    /// Podrobnosti (adresa, otvíračka, web…) se dotáhnou z Overpass API až při otevření hospody.
    /// Záloha, když GitHub nejde: čtverce mřížky (~14 × 14 km) přímo z Overpassu podle výřezu mapy.
    /// Mapa nestojí žádné čtení z Firestore. Data © přispěvatelé OpenStreetMap (ODbL).
    /// </summary>
    public static class PubCatalog
    {
        public const double LatStep = 0.125;
        public const double LonStep = 0.1875;

        private const string DirName = "hospody_ctverce_v2";
        private const string OldDirName = "hospody_ctverce_v1";      // 3.8: dvakrát větší čtverce
        private const string OldFileName = "hospody_cz64_v3.json";   // starý katalog celého JMK – už se nepoužívá
        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

        /// <summary>Odkud se katalog stahuje (web si ho bere ze svého webu – z GitHubu by ho prohlížeč nepustil).</summary>
        public static string NationalUrl { get; set; } = "https://github.com/El-Pietro/Dezolati/releases/download/katalog/hospody-cz.csv.gz";
        private const string NationalFileName = "hospody_cz_v2.csv.gz";
        private const string OldNationalFileName = "hospody_cz.csv.gz";   // první verze jen s názvy
        private const string DetailsFileName = "hospody_detaily.json";
        private static readonly TimeSpan NationalMaxAge = TimeSpan.FromDays(14);
        private static List<PubInfo>? _national;
        private static readonly Dictionary<string, PubInfo> Details = new();   // dotažené podrobnosti (přebíjí lehké záznamy)
        private static Task? _nationalTask;
        private static DateTime _nationalFailedAt = DateTime.MinValue;

        private static readonly string[] Endpoints =
        {
            "https://overpass-api.de/api/interpreter",
            "https://overpass.private.coffee/api/interpreter",
            "https://overpass.kumi.systems/api/interpreter"
        };

        private static readonly HttpClient Http = CreateHttp();
        private static readonly SemaphoreSlim Lock = new(1, 1);          // stahování po jednom (slušnost k Overpassu)
        private static readonly object MemLock = new();
        private static readonly Dictionary<string, List<PubInfo>> Cells = new();
        private static bool _diskLoaded;
        private static List<PubInfo> _pubs = new();
        private static Dictionary<string, PubInfo> _byId = new();

        /// <summary>Přibyly hospody (stažený čtverec) – mapa se překreslí.</summary>
        public static event Action? Changed;

        private static string Dir => Path.Combine(FileSystem.AppDataDirectory, DirName);
        private static string CellPath(string key) => Path.Combine(Dir, key + ".json");
        private static string NationalPath => Path.Combine(FileSystem.AppDataDirectory, NationalFileName);
        private static string DetailsPath => Path.Combine(FileSystem.AppDataDirectory, DetailsFileName);

        /// <summary>Je v telefonu katalog celé ČR (pak se čtverce nestahují)?</summary>
        public static bool HasNational
        {
            get { lock (MemLock) return _national != null; }
        }

        /// <summary>Právě se stahuje katalog celé ČR.</summary>
        public static bool NationalLoading
        {
            get { lock (MemLock) return _nationalTask is { IsCompleted: false }; }
        }

        private static HttpClient CreateHttp()
        {
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(100) };
            // Overpass chce slušně představenou appku (vlastní User-Agent + Referer),
            // jinak vrací 406 Not Acceptable
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Dezolati/3.9 (+https://github.com/El-Pietro/Dezolati)");
            http.DefaultRequestHeaders.Referrer = new Uri("https://github.com/El-Pietro/Dezolati");
            return http;
        }

        // ---------------- čtverce ----------------

        public static string CellOf(double lat, double lon) =>
            $"{(int)Math.Floor(lat / LatStep)}_{(int)Math.Floor(lon / LonStep)}";

        /// <summary>Čtverce, které pokrývají obdélník (seřazené od středu).</summary>
        public static List<string> CellsIn(double south, double west, double north, double east)
        {
            var result = new List<(string Key, double Dist)>();
            var cy = (south + north) / 2; var cx = (west + east) / 2;
            for (var y = (int)Math.Floor(south / LatStep); y <= (int)Math.Floor(north / LatStep); y++)
                for (var x = (int)Math.Floor(west / LonStep); x <= (int)Math.Floor(east / LonStep); x++)
                {
                    var d = Math.Abs((y + 0.5) * LatStep - cy) + Math.Abs((x + 0.5) * LonStep - cx);
                    result.Add(($"{y}_{x}", d));
                }
            return result.OrderBy(r => r.Dist).Select(r => r.Key).ToList();
        }

        /// <summary>Čtverec, ve kterém bod leží, a k němu sousední, je-li bod blízko okraje (do ~1 km).</summary>
        public static List<string> CellsNear(double lat, double lon) =>
            CellsIn(lat - 0.01, lon - 0.015, lat + 0.01, lon + 0.015);

        /// <summary>Čtverec je pokrytý katalogem (ČR nebo stažená země) – pak se z Overpassu nestahuje.</summary>
        public static bool HasCell(string key)
        {
            lock (MemLock) return Cells.ContainsKey(key) || IsCovered(key);
        }

        // volat pod MemLock
        private static bool IsCovered(string key)
        {
            if (_covered.Contains(key)) return true;
            if (_national == null) return false;
            var (lat, lon) = CellCenter(key);
            return CzBorder.Contains(lat, lon);   // prázdné čtverce v ČR (lesy) katalog pokrývá taky
        }

        private static (double Lat, double Lon) CellCenter(string key)
        {
            var parts = key.Split('_');
            return ((int.Parse(parts[0], CultureInfo.InvariantCulture) + 0.5) * LatStep,
                    (int.Parse(parts[1], CultureInfo.InvariantCulture) + 0.5) * LonStep);
        }

        /// <summary>Je v telefonu aspoň něco?</summary>
        public static bool HasAny
        {
            get { lock (MemLock) return _national != null || Cells.Count > 0; }
        }

        /// <summary>
        /// Dotáhne chybějící čtverce (a zastaralé obnoví). Po jednom, bez signálu tiše nic.
        /// Vrací, kolik se jich stáhlo. Chyba stahování se vyhodí jen když nic nemáme.
        /// </summary>
        public static async Task<int> EnsureCellsAsync(IEnumerable<string> keys, CancellationToken ct = default)
        {
            await LoadDiskAsync();
            // katalog celé ČR se zrovna stahuje → počkat na něj, čtverce pak nejsou potřeba
            Task? national;
            lock (MemLock) national = _nationalTask;
            if (national is { IsCompleted: false })
                await national.WaitAsync(ct);
            var list = keys.Distinct().ToList();
            // mimo ČR: katalog té země (GitHub), když už je; jinak si o něj říct a zatím čtverce z Overpassu
            if (list.Count > 0)
            {
                var (clat, clon) = CellCenter(list[0]);
                try { await EnsureForeignAsync(clat, clon, ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Katalog země: {ex.Message}"); }
            }
            keys = list.Where(k => { lock (MemLock) return !IsCovered(k); }).ToList();

            var downloaded = 0;
            Exception? last = null;
            foreach (var key in keys.Distinct())
            {
                ct.ThrowIfCancellationRequested();
                var path = CellPath(key);
                var fresh = File.Exists(path) && DateTime.Now - File.GetLastWriteTime(path) < MaxAge;
                if (fresh && HasCell(key)) continue;
                if (!Net.IsOnline) break;

                await Lock.WaitAsync(ct);
                try
                {
                    // mezitím ho mohl stáhnout někdo jiný
                    if (File.Exists(path) && DateTime.Now - File.GetLastWriteTime(path) < MaxAge && HasCell(key)) continue;
                    var pubs = await DownloadCellAsync(key, ct);
                    await SaveCellAsync(key, pubs);
                    lock (MemLock) { Cells[key] = pubs; Rebuild(); }
                    downloaded++;
                    Changed?.Invoke();   // ukázat hned, nečekat na ostatní čtverce
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    last = ex;
                    System.Diagnostics.Debug.WriteLine($"Čtverec {key}: {ex.Message}");
                }
                finally
                {
                    Lock.Release();
                }
            }
            if (last != null && downloaded == 0 && !HasAny) throw last;
            return downloaded;
        }

        /// <summary>Všechno, co je v telefonu (nic nestahuje). force se už nepoužívá.</summary>
        public static async Task<IReadOnlyList<PubInfo>> GetAsync(bool force = false)
        {
            await LoadDiskAsync();
            lock (MemLock) return _pubs;
        }

        /// <summary>Katalog v telefonu; null = zatím nic staženého.</summary>
        public static async Task<IReadOnlyList<PubInfo>?> GetCachedAsync()
        {
            await LoadDiskAsync();
            lock (MemLock) return Cells.Count == 0 && _national == null ? null : _pubs;
        }

        public static PubInfo? Find(string id)
        {
            lock (MemLock) return _byId.TryGetValue(id, out var p) ? p : null;
        }

        /// <summary>Hospody do maxMeters, od nejbližší (ruční oprava místa na lístku).</summary>
        public static List<(PubInfo Pub, double Meters)> Around(double lat, double lon, double maxMeters, int count)
        {
            List<PubInfo> pubs;
            lock (MemLock) pubs = _pubs;
            return pubs.Where(p => Math.Abs(p.Lat - lat) < 0.01 && Math.Abs(p.Lon - lon) < 0.015)
                .Select(p => (p, DistanceMeters(lat, lon, p.Lat, p.Lon)))
                .Where(x => x.Item2 <= maxMeters).OrderBy(x => x.Item2).Take(count).ToList();
        }

        /// <summary>Nejbližší hospoda do maxMeters (null = nic v dosahu).</summary>
        public static PubInfo? Nearest(double lat, double lon, double maxMeters)
        {
            List<PubInfo> pubs;
            lock (MemLock) pubs = _pubs;
            PubInfo? best = null;
            var bestDist = maxMeters;
            foreach (var p in pubs)
            {
                if (Math.Abs(p.Lat - lat) > 0.01 || Math.Abs(p.Lon - lon) > 0.015) continue;   // rychlé síto
                var d = DistanceMeters(lat, lon, p.Lat, p.Lon);
                if (d <= bestDist)
                {
                    bestDist = d;
                    best = p;
                }
            }
            return best;
        }

        public static double DistanceMeters(double lat1, double lon1, double lat2, double lon2)
        {
            const double R = 6371000;
            double Rad(double deg) => deg * Math.PI / 180;
            var dLat = Rad(lat2 - lat1);
            var dLon = Rad(lon2 - lon1);
            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                    Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return 2 * R * Math.Asin(Math.Min(1, Math.Sqrt(a)));
        }

        // ---------------- interní ----------------

        private static void Rebuild()
        {
            var catalogs = (_national ?? new List<PubInfo>()).Concat(Foreign.Values.SelectMany(c => c)).ToList();
            _covered = catalogs.Select(p => CellOf(p.Lat, p.Lon)).ToHashSet();
            var all = catalogs.Concat(Cells.Values.SelectMany(c => c));
            var byId = new Dictionary<string, PubInfo>();
            foreach (var p in all)
            {
                if (byId.TryGetValue(p.Id, out var have) && !(have.Light && !p.Light)) continue;   // jen jednou, plný má přednost
                byId[p.Id] = p;
            }
            foreach (var d in Details.Values)
                if (byId.ContainsKey(d.Id)) byId[d.Id] = d;
            _byId = byId;
            _pubs = byId.Values.ToList();
        }

        /// <summary>Jednou za spuštění: čtverce z telefonu do paměti (a smazat starý krajský katalog).</summary>
        private static async Task LoadDiskAsync()
        {
            if (_diskLoaded)
            {
                StartNationalRefresh();
                return;
            }
            await Lock.WaitAsync();
            try
            {
                if (_diskLoaded) return;
                try { File.Delete(Path.Combine(FileSystem.AppDataDirectory, OldFileName)); } catch { }
                try { Directory.Delete(Path.Combine(FileSystem.AppDataDirectory, OldDirName), recursive: true); } catch { }
                try { File.Delete(Path.Combine(FileSystem.AppDataDirectory, OldNationalFileName)); } catch { }
                Directory.CreateDirectory(Dir);
                var loaded = new Dictionary<string, List<PubInfo>>();
                foreach (var file in Directory.GetFiles(Dir, "*.json"))
                {
                    try
                    {
                        await using var stream = File.OpenRead(file);
                        var pubs = await JsonSerializer.DeserializeAsync<List<PubInfo>>(stream);
                        if (pubs != null) loaded[Path.GetFileNameWithoutExtension(file)] = pubs;
                    }
                    catch { /* poškozený čtverec → stáhne se znovu */ }
                }
                List<PubInfo>? national = null;
                try
                {
                    if (File.Exists(NationalPath))
                        national = ParseGz(await File.ReadAllBytesAsync(NationalPath));
                }
                catch { /* poškozený → stáhne se znovu */ }
                List<PubInfo>? details = null;
                try
                {
                    if (File.Exists(DetailsPath))
                    {
                        await using var stream = File.OpenRead(DetailsPath);
                        details = await JsonSerializer.DeserializeAsync<List<PubInfo>>(stream);
                    }
                }
                catch { }
                var foreign = LoadForeignFromDisk();
                lock (MemLock)
                {
                    foreach (var kv in loaded) Cells[kv.Key] = kv.Value;
                    if (national is { Count: > 0 }) _national = national;
                    foreach (var kv in foreign) Foreign[kv.Key] = kv.Value;
                    if (details != null) foreach (var d in details) Details[d.Id] = d;
                    Rebuild();
                }
                _diskLoaded = true;
            }
            finally
            {
                Lock.Release();
            }
            StartNationalRefresh();
        }

        // ---------------- katalogy zahraničí (GitHub, podle toho, kde někdo z appky je) ----------------
        //
        // Index katalog.json u vydání „katalog“: {"regions":[{"id","name","file","bbox":[w,s,e,n],"updated","count"}]}.
        // Jsem mimo ČR → vezmu nejmenší oblast, do které padnu, a stáhnu její hospody (obnova po 14 dnech).
        // Oblast v indexu není (nebo i je – ať se týdně obnovuje) → zápis CatalogWanted/{zaokrouhlená poloha}
        // a GitHub Action (deploy/hospody-svet.yml) ji do hodiny postaví. Mezitím čtverce z Overpassu.

        /// <summary>Kde leží katalogy zemí (web je má u sebe v data/, appka bere z GitHubu).</summary>
        public static string ForeignBaseUrl { get; set; } = "https://github.com/El-Pietro/Dezolati/releases/download/katalog/";
        private const string ForeignDirName = "hospody_zeme";
        private static readonly TimeSpan ForeignMaxAge = TimeSpan.FromDays(14);
        private static readonly TimeSpan IndexMaxAge = TimeSpan.FromHours(6);
        private static string ForeignDir => Path.Combine(FileSystem.AppDataDirectory, ForeignDirName);
        private static string IndexPath => Path.Combine(ForeignDir, "katalog.json");
        private static readonly Dictionary<string, List<PubInfo>> Foreign = new();   // oblast → hospody
        private static HashSet<string> _covered = new();                           // čtverce s hospodami z katalogů
        private static List<ForeignRegion>? _index;
        private static DateTime _indexAt = DateTime.MinValue, _foreignFailedAt = DateTime.MinValue;
        private static readonly SemaphoreSlim ForeignLock = new(1, 1);

        private sealed record ForeignRegion(string Id, string File, double W, double S, double E, double N)
        {
            public bool Contains(double lat, double lon) => lat >= S && lat <= N && lon >= W && lon <= E;
            public double Area => (E - W) * (N - S);
        }

        private static List<ForeignRegion> ParseIndex(string json)
        {
            var list = new List<ForeignRegion>();
            using var doc = JsonDocument.Parse(json);
            foreach (var r in doc.RootElement.GetProperty("regions").EnumerateArray())
            {
                var b = r.GetProperty("bbox");
                list.Add(new ForeignRegion(r.GetProperty("id").GetString() ?? "", r.GetProperty("file").GetString() ?? "",
                    b[0].GetDouble(), b[1].GetDouble(), b[2].GetDouble(), b[3].GetDouble()));
            }
            return list.Where(r => r.Id.Length > 0 && r.File.EndsWith(".csv.gz", StringComparison.Ordinal)).ToList();
        }

        private static Dictionary<string, List<PubInfo>> LoadForeignFromDisk()
        {
            var result = new Dictionary<string, List<PubInfo>>();
            try
            {
                if (!File.Exists(IndexPath)) return result;
                _index = ParseIndex(File.ReadAllText(IndexPath));
                foreach (var r in _index)
                {
                    var path = Path.Combine(ForeignDir, r.File);
                    if (!File.Exists(path)) continue;
                    try { result[r.Id] = ParseGz(File.ReadAllBytes(path)); } catch { }
                }
            }
            catch { }
            return result;
        }

        private static async Task EnsureForeignAsync(double lat, double lon, CancellationToken ct)
        {
            if (CzBorder.Contains(lat, lon)) return;
            await ForeignLock.WaitAsync(ct);
            try
            {
                // index (malý soubor) – z paměti, z telefonu, nebo čerstvý z GitHubu
                if ((_index == null || DateTime.UtcNow - _indexAt > IndexMaxAge) && Net.IsOnline
                    && DateTime.UtcNow - _foreignFailedAt > TimeSpan.FromMinutes(10))
                {
                    try
                    {
                        var json = await Http.GetStringAsync(ForeignBaseUrl + "katalog.json", ct);
                        _index = ParseIndex(json);
                        Directory.CreateDirectory(ForeignDir);
                        await File.WriteAllTextAsync(IndexPath, json, ct);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                    catch (Exception ex)
                    {
                        _foreignFailedAt = DateTime.UtcNow;   // index ještě není / bez signálu → čtverce
                        System.Diagnostics.Debug.WriteLine($"Index katalogů: {ex.Message}");
                    }
                    _indexAt = DateTime.UtcNow;
                }

                _ = WishAsync(lat, lon);   // ať se katalog téhle oblasti postaví / týdně obnovuje
                var region = _index?.Where(r => r.Contains(lat, lon)).OrderBy(r => r.Area).FirstOrDefault();
                if (region == null) return;

                var path = Path.Combine(ForeignDir, region.File);
                var fresh = File.Exists(path) && DateTime.Now - File.GetLastWriteTime(path) < ForeignMaxAge;
                bool loaded;
                lock (MemLock) loaded = Foreign.ContainsKey(region.Id);
                if (fresh && loaded) return;
                if (!fresh && Net.IsOnline)
                {
                    var bytes = await Http.GetByteArrayAsync(ForeignBaseUrl + region.File, ct);
                    var pubs = ParseGz(bytes);
                    Directory.CreateDirectory(ForeignDir);
                    await File.WriteAllBytesAsync(path + ".tmp", bytes, ct);
                    File.Move(path + ".tmp", path, overwrite: true);
                    lock (MemLock) { Foreign[region.Id] = pubs; Rebuild(); }
                }
                else if (File.Exists(path) && !loaded)
                {
                    var pubs = ParseGz(await File.ReadAllBytesAsync(path, ct));
                    lock (MemLock) { Foreign[region.Id] = pubs; Rebuild(); }
                }
                else return;
                Changed?.Invoke();
            }
            finally
            {
                ForeignLock.Release();
            }
        }

        /// <summary>„Někdo z appky je tady“ (poloha zaokrouhlená na půl stupně, ~50 km) – nejvýš jednou za den.</summary>
        private static async Task WishAsync(double lat, double lon)
        {
            try
            {
                if (AuthSession.Uid == null || !Net.IsOnline) return;
                double rl = Math.Round(lat * 2) / 2, ro = Math.Round(lon * 2) / 2;
                var key = string.Create(CultureInfo.InvariantCulture, $"{rl:0.0}_{ro:0.0}");
                var today = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (Preferences.Get("catalog_wish_" + key, "") == today) return;
                await FirestoreRest.PatchAsync($"CatalogWanted/{key}", new Dictionary<string, object?>
                {
                    ["Lat"] = rl, ["Lon"] = ro, ["At"] = DateTime.UtcNow
                });
                Preferences.Set("catalog_wish_" + key, today);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Přání katalogu: {ex.Message}");
            }
        }

        // ---------------- katalog celé ČR (GitHub) ----------------

        /// <summary>Chybí / je starší než 14 dní → stáhnout na pozadí (starý se mezitím používá).</summary>
        private static void StartNationalRefresh()
        {
            try
            {
                var fresh = File.Exists(NationalPath) && DateTime.Now - File.GetLastWriteTime(NationalPath) < NationalMaxAge;
                if (fresh && HasNational) return;
            }
            catch { }
            if (!Net.IsOnline || DateTime.UtcNow - _nationalFailedAt < TimeSpan.FromMinutes(10)) return;
            lock (MemLock)
            {
                if (_nationalTask is { IsCompleted: false }) return;
                _nationalTask = Task.Run(DownloadNationalAsync);
            }
        }

        private static async Task DownloadNationalAsync()
        {
            try
            {
                var bytes = await Http.GetByteArrayAsync(NationalUrl);
                var pubs = ParseGz(bytes);
                if (pubs.Count < 1000) throw new InvalidOperationException($"Katalog má jen {pubs.Count} podniků.");

                var tmp = NationalPath + ".tmp";
                await File.WriteAllBytesAsync(tmp, bytes);
                File.Move(tmp, NationalPath, overwrite: true);

                List<string> dropped;
                lock (MemLock)
                {
                    _national = pubs;
                    Rebuild();
                    // čtverce, které katalog pokrývá, už nejsou potřeba (zahraniční zůstávají)
                    dropped = Cells.Keys.Where(IsCovered).ToList();
                    foreach (var k in dropped) Cells.Remove(k);
                    Rebuild();
                }
                foreach (var k in dropped) try { File.Delete(CellPath(k)); } catch { }
            }
            catch (Exception ex)
            {
                _nationalFailedAt = DateTime.UtcNow;
                System.Diagnostics.Debug.WriteLine($"Katalog ČR: {ex.Message}");
            }
            Changed?.Invoke();   // i při chybě – mapa přestane psát „stahuji“ a zkusí čtverce
        }

        private static List<PubInfo> ParseGz(byte[] gz)
        {
            using var ms = new MemoryStream(gz);
            using var zip = new GZipStream(ms, CompressionMode.Decompress);
            using var reader = new StreamReader(zip, Encoding.UTF8);
            var csv = reader.ReadToEnd();
            if (!csv.StartsWith("@type", StringComparison.Ordinal)) throw new InvalidDataException("Katalog není CSV z Overpassu.");
            // katalog s adresou, otvíračkou, webem… (stejné sloupce jako Columns) → podrobnosti se pak nestahují vůbec
            var header = csv.AsSpan(0, Math.Max(0, csv.IndexOf('\n')));
            return header.Count('\t') >= 16 ? Parse(csv) : ParseLight(csv);
        }

        private static async Task SaveCellAsync(string key, List<PubInfo> pubs)
        {
            Directory.CreateDirectory(Dir);
            var path = CellPath(key);
            var tmp = path + ".tmp";
            await using (var stream = File.Create(tmp))
                await JsonSerializer.SerializeAsync(stream, pubs);
            File.Move(tmp, path, overwrite: true);
        }

        // sloupce CSV výstupu (pořadí musí sedět s Parse)
        private const string Columns =
            "::type,::id,::lat,::lon,name,amenity,\"addr:street\",\"addr:place\",\"addr:housenumber\"," +
            "\"addr:conscriptionnumber\",\"addr:city\",brewery,opening_hours," +
            "website,\"contact:website\",phone,\"contact:phone\"";

        // Do mapy stačí poloha, typ a název; adresa, otvíračka, web… se dotáhnou až při otevření hospody.
        // Je to několikrát menší odpověď, takže projdou i husté oblasti (Praha).
        private const string LightColumns = "::type,::id,::lat,::lon,name,amenity";

        private static async Task<List<PubInfo>> DownloadCellAsync(string key, CancellationToken ct)
        {
            var parts = key.Split('_');
            var y = int.Parse(parts[0], CultureInfo.InvariantCulture);
            var x = int.Parse(parts[1], CultureInfo.InvariantCulture);
            return await DownloadBoxAsync(y * LatStep, x * LonStep, (y + 1) * LatStep, (x + 1) * LonStep, 0, ct);
        }

        /// <summary>Obdélník; když na něj server nestačí (moc podniků), rozdělí se na 4 menší (max. 2×).</summary>
        private static async Task<List<PubInfo>> DownloadBoxAsync(double s, double w, double n, double e, int depth, CancellationToken ct)
        {
            try
            {
                return await QueryAsync(LightColumns, BoxFilter(s, w, n, e), light: true, ct);
            }
            catch (TooBigException) when (depth < 2)
            {
                var midLat = (s + n) / 2;
                var midLon = (w + e) / 2;
                var result = new List<PubInfo>();
                result.AddRange(await DownloadBoxAsync(s, w, midLat, midLon, depth + 1, ct));
                result.AddRange(await DownloadBoxAsync(s, midLon, midLat, e, depth + 1, ct));
                result.AddRange(await DownloadBoxAsync(midLat, w, n, midLon, depth + 1, ct));
                result.AddRange(await DownloadBoxAsync(midLat, midLon, n, e, depth + 1, ct));
                return result;
            }
        }

        private static string BoxFilter(double s, double w, double n, double e)
        {
            string F(double v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
            return $"nwr[\"amenity\"~\"^(pub|bar|biergarten|restaurant)$\"]({F(s)},{F(w)},{F(n)},{F(e)});";
        }

        /// <summary>Server odpověděl, že je toho na jeden dotaz moc (timeout / nedostatek paměti).</summary>
        private sealed class TooBigException : Exception
        {
            public TooBigException(string message) : base(message) { }
        }

        private static async Task<List<PubInfo>> QueryAsync(string columns, string filter, bool light, CancellationToken ct)
        {
            // CSV místo JSON = několikanásobně menší přenos; out center = u budov střed
            var query = $"[out:csv({columns})][timeout:80];" + filter + "out center;";

            var errors = new List<string>();
            var tooBig = 0;
            foreach (var url in Endpoints)
            {
                var host = new Uri(url).Host;
                try
                {
                    using var content = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("data", query) });
                    using var resp = await Http.PostAsync(url, content, ct);
                    var body = await resp.Content.ReadAsStringAsync(ct);
                    if (!resp.IsSuccessStatusCode)
                    {
                        if ((int)resp.StatusCode is 504 or 503) tooBig++;
                        errors.Add($"{host}: HTTP {(int)resp.StatusCode} {Snippet(body)}");
                        continue;
                    }
                    // prázdný čtverec (les, pole) je v pořádku – jen musí přijít hlavička CSV
                    if (!body.StartsWith("@type", StringComparison.Ordinal))
                    {
                        if (body.Contains("timed out", StringComparison.OrdinalIgnoreCase)
                            || body.Contains("out of memory", StringComparison.OrdinalIgnoreCase)
                            || body.Contains("runtime error", StringComparison.OrdinalIgnoreCase))
                            tooBig++;
                        errors.Add($"{host}: nečekaná odpověď – {Snippet(body)}");
                        continue;
                    }
                    return light ? ParseLight(body) : Parse(body);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (TaskCanceledException ex)
                {
                    // vypršel náš limit → odpověď je nejspíš moc velká / server nestíhá
                    tooBig++;
                    errors.Add($"{host}: vypršel čas ({ex.Message})");
                }
                catch (Exception ex)
                {
                    var inner = ex.InnerException?.Message;
                    errors.Add($"{host}: {ex.GetType().Name}: {ex.Message}" + (inner != null ? $" ({inner})" : ""));
                }
            }

            foreach (var e in errors) System.Diagnostics.Debug.WriteLine("Overpass: " + e);
            var message = "Seznam hospod se nepodařilo stáhnout.\n" + string.Join("\n", errors);
            if (tooBig > 0) throw new TooBigException(message);
            throw new InvalidOperationException(message);
        }

        // ---------------- podrobnosti jedné hospody (až při otevření) ----------------

        /// <summary>
        /// Hospoda stažená jen v základu → dotáhnout adresu, otvíračku, web, telefon, pivovar (1 malý dotaz)
        /// a uložit do čtverce, ať se to příště nestahuje. Bez signálu vrátí, co je.
        /// </summary>
        public static async Task<PubInfo> EnsureDetailsAsync(PubInfo pub, CancellationToken ct = default)
        {
            if (!pub.Light || pub.Id.Length < 2 || !Net.IsOnline) return pub;
            var type = pub.Id[0] switch { 'w' => "way", 'r' => "relation", _ => "node" };
            if (!long.TryParse(pub.Id[1..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var osmId)) return pub;

            List<PubInfo> found;
            try { found = await QueryAsync(Columns, $"{type}({osmId});", light: false, ct); }
            catch { return pub; }

            // v OSM už není / nemá jméno → aspoň se to příště nezkouší znovu
            var detailed = found.FirstOrDefault() ?? pub with { Light = false };
            List<PubInfo> copy;
            lock (MemLock)
            {
                Details[pub.Id] = detailed;
                Rebuild();
                copy = Details.Values.ToList();
            }
            try
            {
                var tmp = DetailsPath + ".tmp";
                await using (var stream = File.Create(tmp))
                    await JsonSerializer.SerializeAsync(stream, copy);
                File.Move(tmp, DetailsPath, overwrite: true);
            }
            catch { }
            return detailed;
        }

        /// <summary>Jen poloha, typ a název (podrobnosti později).</summary>
        internal static List<PubInfo> ParseLight(string csv)
        {
            var result = new List<PubInfo>();
            var lines = csv.Split('\n');
            for (var i = 1; i < lines.Length; i++) // 0 = hlavička
            {
                var c = lines[i].TrimEnd('\r').Split('\t');
                if (c.Length < 6) continue;
                var name = c[4].Trim();
                if (name.Length == 0) continue;
                if (!double.TryParse(c[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
                    !double.TryParse(c[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var lon))
                    continue;
                var type = c[0].Trim();
                var id = (type.Length > 0 ? type[0] : 'n') + c[1].Trim();
                result.Add(new PubInfo(id, name, c[5].Trim(), Math.Round(lat, 6), Math.Round(lon, 6),
                    null, null, null, null, null, Light: true));
            }
            return result;
        }

        private static string Snippet(string body)
        {
            var oneLine = string.Join(' ', body.Split(new[] { '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries));
            // z HTML chybové stránky vytáhnout jen text
            oneLine = System.Text.RegularExpressions.Regex.Replace(oneLine, "<[^>]+>", " ");
            oneLine = System.Text.RegularExpressions.Regex.Replace(oneLine, @"\s+", " ").Trim();
            return oneLine.Length > 160 ? oneLine[..160] + "…" : oneLine;
        }

        // OSM umí víc hodnot oddělených středníkem → stačí první
        private static string? FirstOf(params string[] values)
        {
            foreach (var v in values)
            {
                var first = v.Split(';')[0].Trim();
                if (first.Length > 0) return first;
            }
            return null;
        }

        internal static List<PubInfo> Parse(string csv)
        {
            var result = new List<PubInfo>();
            var lines = csv.Split('\n');
            for (var i = 1; i < lines.Length; i++) // 0 = hlavička
            {
                var line = lines[i].TrimEnd('\r');
                if (line.Length == 0) continue;
                var c = line.Split('\t');
                string Col(int idx) => idx < c.Length ? c[idx].Trim() : "";

                var name = Col(4);
                if (name.Length == 0) continue; // bezejmenné stánky vynechat
                if (!double.TryParse(Col(2), NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
                    !double.TryParse(Col(3), NumberStyles.Float, CultureInfo.InvariantCulture, out var lon))
                    continue;

                var type = Col(0);
                var id = (type.Length > 0 ? type[0] : 'n') + Col(1);

                var street = Col(6).Length > 0 ? Col(6) : Col(7);
                var number = Col(8).Length > 0 ? Col(8) : Col(9);
                var city = Col(10);
                var parts = new List<string>();
                var streetPart = $"{street} {number}".Trim();
                if (streetPart.Length > 0) parts.Add(streetPart);
                if (city.Length > 0 && city != street) parts.Add(city);

                result.Add(new PubInfo(
                    id, name, Col(5),
                    Math.Round(lat, 6), Math.Round(lon, 6),
                    parts.Count > 0 ? string.Join(", ", parts) : null,
                    Col(11).Length > 0 ? Col(11) : null,
                    Col(12).Length > 0 ? Col(12) : null,
                    FirstOf(Col(13), Col(14)),
                    FirstOf(Col(15), Col(16))));
            }
            return result;
        }
    }
    /// <summary>
    /// Hrubá hranice ČR (~5 km přesnost) – co katalog ČR pokrývá a kdy hledat katalog jiné země.
    /// Obdélník nestačí: Drážďany nebo Linec by v něm byly „v ČR“.
    /// </summary>
    public static class CzBorder
    {
        // (zem. délka, šířka) po směru hodin od Aše
        private static readonly (double Lon, double Lat)[] Poly =
        {
            (12.09, 50.25), (12.30, 50.33), (12.51, 50.40), (12.94, 50.41), (13.25, 50.59), (13.55, 50.71), (13.90, 50.79),
            (14.22, 50.87), (14.38, 51.03), (14.55, 51.00), (14.82, 50.87), (14.98, 51.02), (15.26, 50.97), (15.53, 50.78),
            (15.83, 50.76), (16.10, 50.66), (16.27, 50.67), (16.44, 50.57), (16.21, 50.42), (16.55, 50.16), (16.70, 50.10),
            (16.88, 50.22), (16.95, 50.44), (17.05, 50.45), (17.20, 50.36), (17.45, 50.24), (17.72, 50.32), (17.70, 50.18), (18.03, 50.07),
            (18.05, 49.97), (18.58, 49.91), (18.85, 49.52), (18.55, 49.48), (18.39, 49.33), (18.10, 49.09), (17.83, 48.92),
            (17.52, 48.81), (17.10, 48.85), (16.94, 48.62), (16.66, 48.79), (16.40, 48.73), (16.08, 48.75), (15.80, 48.87),
            (15.42, 48.99), (15.15, 48.99), (14.98, 48.78), (14.71, 48.59), (14.32, 48.55), (14.04, 48.62), (13.82, 48.77),
            (13.51, 48.94), (13.18, 49.14), (12.90, 49.34), (12.66, 49.43), (12.51, 49.68), (12.40, 49.76), (12.47, 49.95),
            (12.27, 50.08), (12.20, 50.12), (12.10, 50.20)
        };

        public static bool Contains(double lat, double lon)
        {
            if (lat < 48.5 || lat > 51.1 || lon < 12.0 || lon > 18.9) return false;
            var inside = false;
            for (int i = 0, j = Poly.Length - 1; i < Poly.Length; j = i++)
            {
                var (xi, yi) = Poly[i];
                var (xj, yj) = Poly[j];
                if ((yi > lat) != (yj > lat) && lon < (xj - xi) * (lat - yi) / (yj - yi) + xi) inside = !inside;
            }
            return inside;
        }
    }
}
