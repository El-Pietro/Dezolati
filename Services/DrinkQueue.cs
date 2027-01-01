using System.Text.Json;
using System.Text.Json.Nodes;

namespace Dezolati.Services
{
    /// <summary>Jeden zápis čekající na odeslání. Hodnoty můžou být záporné (škrtnutí čárky).</summary>
    public record PendingDrink(
        string Id,              // = ID dokumentu v Drinks → odeslání je idempotentní
        DateTime At,            // kdy se pilo (UTC)
        DateTime Day,           // hospodský den, určený v okamžiku pití
        int Pivo,
        int Vino,
        int Panaky,
        bool Correction,        // škrtnutí → neposouvá poslední drink
        string? Name,
        string? PubId = null,   // ve které hospodě (když je zapnuté poznávání hospody)
        string? PubName = null,
        bool SharePub = false,  // hlásit kámošům (oznámení + „teď sedí“ v profilu)
        string? Place = null,   // hospoda / doma / jinde / null = nevím (Services/Places.cs)
        int Kc = 0,             // kolik to stálo (u škrtnutí záporné)
        bool NewVisit = false,  // první zápis dne v téhle hospodě (statistika návštěv)
        bool ShareDrink = false,// hlásit kámošům, že piju (server pošle „X si dala pivo“ při novém sezení)
        double? PubLat = null,  // poloha hospody – kámoši ji uvidí na mapě (jen při hlášení i s polohou)
        double? PubLon = null,
        bool PromileSet = false,       // zapsat odhad promile do profilu (kámoši ho uvidí); null hodnota = smazat
        double? PromileValue = null,
        int Michacky = 0,              // míchané drinky (od 3.12)
        string? PanakDruh = null,      // druh panáků v zápisu (Services/PanakDruhy.cs), null = Ostatní
        string? TrhId = null,          // event: vánoční trh poznaný v telefonu (Services/Events.cs)
        double? EvLat = null,          // event: poloha zaokrouhlená na 0,001° (~100 m) – zpětné odznaky, vidí jen server
        double? EvLon = null,
        string? AkceId = null,         // akce u kámoše, na které právě jsem (Services/Akce.cs) – server přičte pivo na akční lístek
        int Remind = 0);               // web: připomínka za X minut (naplánuje ji server, functions webReminder), jinak 0

    /// <summary>
    /// Fronta zápisů v telefonu. Každý zápis jde nejdřív sem a hned se zkusí odeslat.
    /// Bez signálu zůstane ve frontě a odešle se při dalším otevření lístku / návratu sítě.
    /// Pořadí se zachovává.
    /// </summary>
    public static class DrinkQueue
    {
        private static readonly SemaphoreSlim FlushLock = new(1, 1);   // jen jedno odesílání naráz
        private static readonly object FileLock = new();                // krátký zámek na čtení/zápis fronty
        private static bool _connectivityHooked;

        private static string Key(string uid) => $"pending_drinks_{uid}";

        public static event EventHandler? Changed;

        /// <summary>Při návratu sítě automaticky odeslat.</summary>
        public static void HookConnectivity()
        {
            if (_connectivityHooked) return;
            _connectivityHooked = true;
            try
            {
                Connectivity.Current.ConnectivityChanged += (_, e) =>
                {
                    if (e.NetworkAccess == NetworkAccess.Internet && AuthSession.Uid is string uid)
                        _ = FlushAsync(uid);
                };
            }
            catch { /* platforma bez podpory – nevadí */ }
        }

        public static List<PendingDrink> Load(string uid)
        {
            try
            {
                var json = Preferences.Get(Key(uid), null as string);
                return string.IsNullOrEmpty(json)
                    ? new List<PendingDrink>()
                    : JsonSerializer.Deserialize<List<PendingDrink>>(json) ?? new List<PendingDrink>();
            }
            catch
            {
                return new List<PendingDrink>();
            }
        }

        private static void Save(string uid, List<PendingDrink> items)
        {
            if (items.Count == 0) Preferences.Remove(Key(uid));
            else Preferences.Set(Key(uid), JsonSerializer.Serialize(items));
            Changed?.Invoke(null, EventArgs.Empty);
        }

        public static void Enqueue(string uid, PendingDrink item)
        {
            lock (FileLock)
            {
                var items = Load(uid);
                items.Add(item);
                Save(uid, items);
            }
            WidgetHook.Changed();   // widget na ploše ukáže zápis hned (i bez signálu)
        }

        private static PendingDrink? Peek(string uid)
        {
            lock (FileLock) return Load(uid).FirstOrDefault();
        }

        private static void Remove(string uid, string id)
        {
            lock (FileLock)
            {
                var items = Load(uid);
                items.RemoveAll(i => i.Id == id);
                Save(uid, items);
            }
        }

        /// <summary>Součet čekajících zápisů pro daný den (aby je lístek ukázal hned).</summary>
        public static (int Pivo, int Vino, int Panaky, int Count, int Michacky) PendingFor(string uid, DateTime day)
        {
            var items = Load(uid).Where(i => i.Day.Date == day.Date).ToList();
            return (items.Sum(i => i.Pivo), items.Sum(i => i.Vino), items.Sum(i => i.Panaky), items.Count, items.Sum(i => i.Michacky));
        }

        public static int Count(string uid) => Load(uid).Count;

        /// <summary>
        /// Pošle frontu na server (po jednom, v pořadí). Vrací true, když je fronta prázdná.
        /// Síťová chyba = konec, zkusí se příště. Jiná (trvalá) chyba = zápis se zahodí, ať fronta neuvízne.
        /// </summary>
        public static async Task<bool> FlushAsync(string uid)
        {
            if (!Net.IsOnline) return Load(uid).Count == 0;

            await FlushLock.WaitAsync();
            try
            {
                while (Peek(uid) is PendingDrink item)
                {
                    var stored = true;
                    try
                    {
                        await FirestoreRest.CommitAsync(BuildWrites(uid, item));
                    }
                    catch (FirestoreException ex) when (ex.IsAlreadyExists)
                    {
                        // už to na serveru je (odpověď se minule ztratila) → hotovo
                    }
                    catch (FirestoreException ex) when (!Net.IsNetworkError(ex))
                    {
                        // databáze zápis odmítla (pravidla, špatná data) → opakování nepomůže, zahodit
                        System.Diagnostics.Debug.WriteLine($"Zápis {item.Id} zahozen: {ex.Message}");
                        stored = false;
                    }
                    catch (Exception ex)
                    {
                        // výpadek sítě nebo cokoli neznámého → nechat ve frontě, zkusí se příště
                        // (dřív se neznámá chyba = zahození → první pivo po ztrátě signálu zmizelo)
                        System.Diagnostics.Debug.WriteLine($"Zápis {item.Id} čeká: {ex.Message}");
                        return false;
                    }

                    Remove(uid, item.Id);
                    // lístek v telefonu ví o zápisu i bez dalšího čtení ze serveru
                    if (stored) LocalCache.ApplyDelta(uid, item.Day, item.Pivo, item.Vino, item.Panaky, item.Michacky);
                }
                return true;
            }
            finally
            {
                FlushLock.Release();
            }
        }

        /// <summary>3–4 zápisy v jedné atomické dávce (u škrtnutí 2): log, denní součet, profil, statistika hospod.</summary>
        private static List<JsonObject> BuildWrites(string uid, PendingDrink d)
        {
            var key = PubDay.Key(d.Day);
            var iso = FirestoreService.IsoDay(d.Day);

            var writes = new List<JsonObject>
            {
                // 1) jednotlivý zápis (log); pevné ID = opakované odeslání nic nezdvojí
                FirestoreRest.SetWrite($"Drinks/{d.Id}", new()
                {
                    ["UserId"] = uid,
                    ["Name"] = d.Name,
                    ["Pivo"] = d.Pivo,
                    ["Vino"] = d.Vino,
                    ["Panaky"] = d.Panaky,
                    ["Michacky"] = d.Michacky,
                    ["PanakDruh"] = d.Panaky != 0 ? PanakDruhy.Find(d.PanakDruh).Key : null,
                    ["DrinkAt"] = d.At,
                    ["Date"] = key,
                    ["Day"] = iso,
                    ["Correction"] = d.Correction,
                    ["PubId"] = d.PubId,       // kde se pilo (statistiky)
                    ["PubName"] = d.PubName,
                    ["SharePub"] = d.SharePub, // Cloud Function pošle kámošům „sedí v hospodě“ jen při true
                    ["Place"] = d.Place,
                    ["Kc"] = d.Kc,
                    ["ShareDrink"] = d.ShareDrink,
                    ["TrhId"] = d.TrhId,
                    ["EvLat"] = d.EvLat,
                    ["EvLon"] = d.EvLon,
                    ["Akce"] = d.AkceId,
                    ["Remind"] = d.Remind > 0 ? d.Remind : null
                }, mustNotExist: true),

                // 2) denní součet – atomicky přičíst (u škrtnutí odečíst)
                //    + pro celkové statistiky appky (functions globalRollup): hodina, hospoda, jestli být v žebříčcích
                DailyWrite(uid, d, key, iso)
            };

            // 3) poslední drink kvůli 3h pauze (škrtnutí ho neposouvá)
            //    + hospoda pro kámoše („teď sedí v …“) – jen když ji hlásí, jinak se smaže
            if (!d.Correction)
            {
                // „I kde“: hospoda, nebo doma / venku i s polohou (kámoši to chtějí vidět na mapě)
                var placeName = d.PubId != null ? d.PubName
                    : d.Place == Services.Place.Home ? "doma"
                    : d.Place == Services.Place.Other ? "venku" : null;
                var shared = d.SharePub && placeName != null;
                // emoji u jména v Kámoších: čeho bylo v zápisu nejvíc (remíza → tvrdší)
                var kind = d.Panaky > 0 && d.Panaky >= d.Pivo && d.Panaky >= d.Vino && d.Panaky >= d.Michacky ? "panak"
                         : d.Michacky > 0 && d.Michacky >= d.Pivo && d.Michacky >= d.Vino ? "michacka"
                         : d.Vino > 0 && d.Vino >= d.Pivo ? "vino" : "pivo";
                var userFields = new Dictionary<string, object?>
                {
                    ["UserId"] = uid,          // „kdo teď pije“ hledá kámoše podle UserId
                    ["LastDrinkAt"] = d.At,
                    ["LastDrinkDay"] = key,
                    ["LastDrinkKind"] = kind,
                    ["CurrentPubId"] = shared ? d.PubId : null,
                    ["CurrentPubName"] = shared ? placeName : null,
                    ["CurrentPubAt"] = shared ? d.At : null,
                    ["CurrentPubLat"] = shared ? d.PubLat : null,
                    ["CurrentPubLon"] = shared ? d.PubLon : null
                };
                if (d.PromileSet)
                {
                    userFields["PromileValue"] = d.PromileValue;
                    userFields["PromileAt"] = d.PromileValue != null ? d.At : null;
                }
                writes.Add(FirestoreRest.SetWrite($"Users/{uid}", userFields, mask: userFields.Keys.ToList()));
            }
            else if (d.PromileSet)
            {
                // škrtnutí / dopsání dneška → opravit i odhad promile, který vidí kámoši
                var promile = new Dictionary<string, object?>
                {
                    ["PromileValue"] = d.PromileValue,
                    ["PromileAt"] = d.PromileValue != null ? d.At : null
                };
                writes.Add(FirestoreRest.SetWrite($"Users/{uid}", promile, mask: promile.Keys.ToList()));
            }

            // 4) statistika hospod (kde nejčastěji piju) – jen u skutečného pití v hospodě
            var total = d.Pivo + d.Vino + d.Panaky + d.Michacky;
            if (!d.Correction && d.PubId != null && total > 0)
            {
                var seg = FieldSegment(d.PubId);
                var inc = new Dictionary<string, long>
                {
                    [$"Pubs.{seg}.Count"] = total,
                    [$"Pubs.{seg}.Kc"] = d.Kc
                };
                if (d.NewVisit) inc[$"Pubs.{seg}.Visits"] = 1;

                writes.Add(FirestoreRest.SetWrite($"UserPubStats/{uid}",
                    new()
                    {
                        ["UserId"] = uid,
                        ["Pubs"] = new Dictionary<string, object?>
                        {
                            [d.PubId] = new Dictionary<string, object?> { ["Name"] = d.PubName, ["LastAt"] = d.At }
                        }
                    },
                    mask: new[] { "UserId", $"Pubs.{seg}.Name", $"Pubs.{seg}.LastAt" },
                    increments: inc));
            }

            return writes;
        }

        /// <summary>Přičtení do denního součtu: kousky, útrata, místo.</summary>
        private static JsonObject DailyWrite(string uid, PendingDrink d, string key, string iso)
        {
            var fields = new Dictionary<string, object?>
            {
                ["UserId"] = uid,
                ["Date"] = key,
                ["Day"] = iso,
                ["UpdatedAt"] = d.At
            };
            var mask = new List<string> { "UserId", "Date", "Day", "UpdatedAt" };
            if (!d.Correction)
            {
                // v žebříčcích jménem jen ten, kdo hlásí pití, nemá tajný režim a nevypnul to v Nastavení
                var p = UserSession.Profile;
                fields["G"] = d.ShareDrink && p?.GlobalHide != true && (p?.MaskFor.Count ?? 0) == 0;
                mask.Add("G");
                if (d.PubId != null && d.PubName != null)
                {
                    fields["PubN"] = new Dictionary<string, object?> { [d.PubId] = d.PubName };
                    mask.Add($"PubN.{FieldSegment(d.PubId)}");
                }
            }
            return FirestoreRest.SetWrite($"DailyDrinks/{FirestoreService.DailyId(uid, d.Day)}", fields, mask: mask, increments: DailyIncrements(d));
        }

        private static Dictionary<string, long> DailyIncrements(PendingDrink d)
        {
            var total = d.Pivo + d.Vino + d.Panaky + d.Michacky;
            var inc = new Dictionary<string, long>
            {
                ["Pivo"] = d.Pivo,
                ["Vino"] = d.Vino,
                ["Panaky"] = d.Panaky,
                ["Michacky"] = d.Michacky,
                ["Total"] = total
            };
            // druhy panáků: vždy všechna pole (index na jejich součet bere jen dny, které je mají)
            var druh = PanakDruhy.Find(d.PanakDruh);
            foreach (var x in PanakDruhy.All) inc[x.Field] = x == druh ? d.Panaky : 0;
            // vždy všechna pole (i nula): součet ve statistikách jde přes složený index
            // a ten obsahuje jen dokumenty, které daná pole mají
            inc["Kc"] = d.Kc;
            inc["PlacePub"] = d.Place == Services.Place.Pub ? total : 0;
            inc["PlaceHome"] = d.Place == Services.Place.Home ? total : 0;
            inc["PlaceOther"] = d.Place == Services.Place.Other ? total : 0;
            // celkové statistiky: v kolik se pilo (místní hodina) a kde (škrtnutí hodinu nezná → jen hospodu)
            if (!d.Correction && total > 0) inc[$"H.h{d.At.ToLocalTime().Hour:00}"] = total;
            if (d.PubId != null && total != 0) inc[$"Pub.{FieldSegment(d.PubId)}"] = total;
            return inc;
        }

        /// <summary>Id hospody jako část cesty k poli (n123, c_ab12… projdou; jinak v `zpětných uvozovkách`).</summary>
        internal static string FieldSegment(string id) =>
            System.Text.RegularExpressions.Regex.IsMatch(id, "^[A-Za-z_][A-Za-z0-9_]*$") ? id : $"`{id.Replace("`", "")}`";
    }
}
