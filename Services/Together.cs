using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Dezolati.Services
{
    /// <summary>Kolik společných večerů s kámošem (a kdy naposledy).</summary>
    public sealed record TogetherInfo(int Count, DateTime? Last);

    /// <summary>
    /// Nejlepší přátelé: společné večery počítá server (functions/index.js trackTogether) do Together/{já} –
    /// hospodský den ve stejné hospodě, nebo mimo hospodu do 150 m od sebe. 1 čtení, drží se 10 min.
    /// </summary>
    public static class Together
    {
        private const string BackfillUrl = "https://europe-west10-dezolati.cloudfunctions.net/togetherBackfill";
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(6) };
        private static (DateTime At, string Uid, Dictionary<string, TogetherInfo> Map)? _cache;

        public static async Task<Dictionary<string, TogetherInfo>> GetAsync(bool force = false)
        {
            if (AuthSession.Uid is not string me) return new();
            if (!force && _cache is { } c && c.Uid == me && DateTime.UtcNow - c.At < TimeSpan.FromMinutes(10)) return c.Map;

            var map = new Dictionary<string, TogetherInfo>();
            var doc = await FirestoreRest.GetAsync($"Together/{me}");
            if (doc?.Fields["Counts"]?["mapValue"]?["fields"] is JsonObject counts)
            {
                var last = doc.StrMap("Last");
                foreach (var (uid, v) in counts)
                {
                    var n = (int)FsDoc.ValueToLong(v);
                    if (n <= 0) continue;
                    DateTime? l = last.TryGetValue(uid, out var s) && s != null
                        && DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ? dt : null;
                    map[uid] = new TogetherInfo(n, l);
                }
            }
            _cache = (DateTime.UtcNow, me, map);
            return map;
        }

        /// <summary>„🥇 “, „🥈 “, „🥉 “, pak „4. “…</summary>
        public static string Medal(int i) => i switch { 0 => "🥇 ", 1 => "🥈 ", 2 => "🥉 ", _ => $"{i + 1}. " };

        public static string Evenings(int n) => Cz.Plural(n, "večer", "večery", "večerů");

        /// <summary>Jen správce: jednorázový dopočet z dosavadních zápisů v hospodách. Vrací text výsledku.</summary>
        public static async Task<string> BackfillAsync()
        {
            var token = await AuthSession.GetTokenAsync();
            using var req = new HttpRequestMessage(HttpMethod.Post, BackfillUrl)
            {
                Content = new StringContent(new JsonObject { ["data"] = new JsonObject() }.ToJsonString(), Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await Http.SendAsync(req);
            var json = await resp.Content.ReadAsStringAsync();
            JsonNode? root;
            try { root = JsonNode.Parse(json); }
            catch (JsonException) { throw new InvalidOperationException($"Server neodpověděl ({(int)resp.StatusCode})."); }
            if (root?["error"] is JsonNode err)
                throw new InvalidOperationException(err["message"]?.GetValue<string>() ?? "Server vrátil chybu.");
            _cache = null;
            var r = root?["result"];
            return $"Prošlo {r?["drinks"]} zápisů, nově započítáno {r?["added"]} společných večerů.";
        }
    }
}
