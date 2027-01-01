using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Dezolati.Services
{
    /// <summary>Součty jednoho člověka v celkových statistikách.</summary>
    public sealed record GlobalUser(string Uid, int P, int V, int S, int M, int T, int Days, int Streak, int Best, string Last, bool Hide);

    /// <summary>Celkové statistiky appky (GlobalStats/prehled, počítá server ráno v 7:00 ze včerejška).</summary>
    public sealed class GlobalData
    {
        public Dictionary<string, GlobalUser> Users { get; init; } = new();
        public Dictionary<string, int> Hours { get; init; } = new();       // "h22" → kousků
        public int[] Weekdays { get; init; } = new int[7];                 // 0 = neděle
        public List<(string Id, string? Name, int Count, int Visits)> Pubs { get; init; } = new();
        public (string Day, int Total)? Record { get; init; }
        public List<(string Day, string Uid, int Total)> Alk { get; init; } = new();
        public Dictionary<string, Dictionary<string, int[]>> Recent { get; init; } = new();   // den → uid → [p,v,s,m]
        public int SumP { get; init; }
        public int SumV { get; init; }
        public int SumS { get; init; }
        public int SumM { get; init; }
        public int SumT { get; init; }
        public int People { get; init; }
        public string Updated { get; init; } = "";
    }

    /// <summary>Načtení a výpočty (týden / měsíc / celkem, filtr na kámoše). 1 čtení denně, pak z telefonu.</summary>
    public static class GlobalStats
    {
        private const string KeyCache = "global_prehled";
        private const string KeyCacheAt = "global_prehled_at";
        private static GlobalData? _data;

        /// <summary>Přehled se počítá v 7:00 → v telefonu platí do příštího rána.</summary>
        public static async Task<GlobalData?> GetAsync(bool force = false)
        {
            var now = DateTime.Now;
            var lastRollup = now.Date.AddHours(7.2);   // ~7:12 (funkce chvíli běží)
            if (now < lastRollup) lastRollup = lastRollup.AddDays(-1);
            var at = new DateTime(Preferences.Get(KeyCacheAt, 0L));
            if (!force && at >= lastRollup)
            {
                if (_data != null) return _data;
                var json = Preferences.Get(KeyCache, "");
                if (json.Length > 0 && JsonNode.Parse(json) is JsonObject cached) return _data = Parse(cached);
            }
            var doc = await FirestoreRest.GetAsync("GlobalStats/prehled");
            if (doc == null) return null;
            Preferences.Set(KeyCache, doc.Fields.ToJsonString());
            Preferences.Set(KeyCacheAt, now.Ticks);
            return _data = Parse(doc.Fields);
        }

        // ---------------- převod z Firestore (mapValue / integerValue …) ----------------

        private static JsonObject? Map(JsonNode? v) => v?["mapValue"]?["fields"] as JsonObject;
        private static int Int(JsonNode? v) => (int)FsDoc.ValueToLong(v);
        private static string? Str(JsonNode? v) => v?["stringValue"]?.GetValue<string>();

        private static GlobalData Parse(JsonObject f)
        {
            var users = new Dictionary<string, GlobalUser>();
            foreach (var (uid, node) in Map(f["U"]) ?? new JsonObject())
            {
                if (Map(node) is not JsonObject u) continue;
                users[uid] = new GlobalUser(uid, Int(u["P"]), Int(u["V"]), Int(u["S"]), Int(u["M"]), Int(u["T"]), Int(u["Days"]),
                    Int(u["Streak"]), Int(u["Best"]), Str(u["Last"]) ?? "", u["Hide"]?["booleanValue"]?.GetValue<bool>() == true);
            }
            var hours = new Dictionary<string, int>();
            foreach (var (k, v) in Map(f["H"]) ?? new JsonObject()) hours[k] = Int(v);
            var wd = new int[7];
            if (f["D"]?["arrayValue"]?["values"] is JsonArray da)
                for (var i = 0; i < Math.Min(7, da.Count); i++) wd[i] = Int(da[i]);
            var pubs = new List<(string, string?, int, int)>();
            foreach (var (id, node) in Map(f["Pubs"]) ?? new JsonObject())
                if (Map(node) is JsonObject p) pubs.Add((id, Str(p["N"]), Int(p["C"]), Int(p["V"])));
            (string, int)? rec = Map(f["Rec"]) is JsonObject r ? (Str(r["Day"]) ?? "", Int(r["T"])) : null;
            var alk = new List<(string, string, int)>();
            if (f["Alk"]?["arrayValue"]?["values"] is JsonArray aa)
                foreach (var a in aa) if (Map(a) is JsonObject x) alk.Add((Str(x["Day"]) ?? "", Str(x["Uid"]) ?? "", Int(x["T"])));
            var recent = new Dictionary<string, Dictionary<string, int[]>>();
            foreach (var (day, node) in Map(f["R"]) ?? new JsonObject())
            {
                var m = new Dictionary<string, int[]>();
                foreach (var (uid, arr) in Map(node) ?? new JsonObject())
                    if (arr?["arrayValue"]?["values"] is JsonArray xs) m[uid] = xs.Select(Int).Concat(new int[4]).Take(4).ToArray();
                recent[day] = m;
            }
            var sum = Map(f["Sum"]) ?? new JsonObject();
            return new GlobalData
            {
                Users = users, Hours = hours, Weekdays = wd, Pubs = pubs, Record = rec, Alk = alk, Recent = recent,
                SumP = Int(sum["P"]), SumV = Int(sum["V"]), SumS = Int(sum["S"]), SumM = Int(sum["M"]), SumT = Int(sum["T"]),
                People = Int(f["People"]), Updated = Str(f["Upd"]) ?? ""
            };
        }

        // ---------------- žebříčky ----------------

        public enum Period { Week, Month, All }
        public enum Kind { Total, Pivo, Vino, Panaky }

        /// <summary>Žebříček (uid, počet) – jen viditelní, volitelně jen z dané množiny (kámoši + já).</summary>
        public static List<(string Uid, int Value)> Ranking(GlobalData g, Period period, Kind kind, ISet<string>? only = null, int take = 10)
        {
            int Pick(int p, int v, int s, int m) => kind switch { Kind.Pivo => p, Kind.Vino => v, Kind.Panaky => s + m, _ => p + v + s + m };
            IEnumerable<(string, int)> rows;
            if (period == Period.All)
                rows = g.Users.Values.Where(u => !u.Hide).Select(u => (u.Uid, Pick(u.P, u.V, u.S, u.M)));
            else
            {
                var days = period == Period.Week ? 7 : 30;
                var from = DateTime.ParseExact(g.Updated.Length > 0 ? g.Updated : "2026-10-01", "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(1 - days);
                var acc = new Dictionary<string, int>();
                foreach (var (day, m) in g.Recent)
                {
                    if (string.CompareOrdinal(day, from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) < 0) continue;
                    foreach (var (uid, a) in m) acc[uid] = acc.GetValueOrDefault(uid) + Pick(a[0], a[1], a[2], a[3]);
                }
                rows = acc.Select(kv => (kv.Key, kv.Value));
            }
            return rows.Where(r => r.Item2 > 0 && (only == null || only.Contains(r.Item1)))
                .OrderByDescending(r => r.Item2).Take(take).ToList();
        }

        /// <summary>Kámoši + já z adresáře (0 čtení navíc).</summary>
        public static async Task<HashSet<string>> MyCircleAsync()
        {
            var me = AuthSession.Uid ?? "";
            var set = new HashSet<string> { me };
            try
            {
                var dir = await NickDirectory.GetAsync();
                if (dir.TryGetValue(me, out var mine)) foreach (var f in mine.Friends) set.Add(f);
            }
            catch { }
            return set;
        }

        public static async Task<Dictionary<string, string>> NicksAsync()
        {
            try { return (await NickDirectory.GetAsync()).ToDictionary(kv => kv.Key, kv => kv.Value.Nick); }
            catch { return new(); }
        }

        public static string Day(string iso) =>
            DateTime.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? d.ToString("d. M.", new CultureInfo("cs-CZ")) : iso;

        /// <summary>„Nejvíc se pije v pátek kolem 22:00“.</summary>
        public static string WhenText(GlobalData g)
        {
            var dayNames = new[] { "v neděli", "v pondělí", "v úterý", "ve středu", "ve čtvrtek", "v pátek", "v sobotu" };
            var d = g.Weekdays.Select((v, i) => (v, i)).MaxBy(x => x.v);
            var h = g.Hours.OrderByDescending(kv => kv.Value).FirstOrDefault();
            var hour = h.Key is string k && int.TryParse(k.TrimStart('h'), out var hh) ? $" kolem {hh}:00" : "";
            return d.v > 0 ? $"Nejvíc se pije {dayNames[d.i]}{hour}." : "";
        }

        /// <summary>Admin: přepočet od 1. 10. 2026 (functions globalBackfill).</summary>
        public static async Task<string> BackfillAsync()
        {
            var token = await AuthSession.GetTokenAsync();
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(6) };
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://europe-west10-dezolati.cloudfunctions.net/globalBackfill")
            {
                Content = new StringContent("{\"data\":{}}", System.Text.Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            using var res = await http.SendAsync(req);
            var body = await res.Content.ReadAsStringAsync();
            var node = JsonNode.Parse(body);
            if (!res.IsSuccessStatusCode) return node?["error"]?["message"]?.GetValue<string>() ?? $"Chyba {(int)res.StatusCode}";
            _data = null;
            Preferences.Remove(KeyCacheAt);
            return node?["result"]?.GetValue<string>() ?? "Hotovo.";
        }
    }
}
