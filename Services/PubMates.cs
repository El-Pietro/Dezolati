namespace Dezolati.Services
{
    /// <summary>
    /// Kámoši, kteří teď sedí ve stejné hospodě jako já: hlásí hospodu (úroveň 2), pili v posledních 3 h
    /// a jejich poslední zápis má stejné id hospody jako můj. Doma / venku id nemá → nikdy „spolu“.
    /// Čte se přes <see cref="FriendsNow"/> (jeden dotaz, drží se 2 min); když nesedím v hospodě, nečte se nic.
    /// </summary>
    public static class PubMates
    {
        public sealed record MyPubInfo(string Id, string Name);

        /// <summary>Kde teď sedím (poslední zápis dneška, z telefonu), jen když jsem pil v posledních 3 h.</summary>
        public static MyPubInfo? MyPub()
        {
            if (AuthSession.Uid is not string uid) return null;
            if (UserSession.LastDrinkAt is not DateTime last || DateTime.UtcNow - last.ToUniversalTime() > FriendsNow.Window) return null;
            var p = PushService.LastPlace(uid, UserSession.CurrentPubDay);
            return p.PubId is string id ? new(id, p.PubName ?? "Hospoda") : null;
        }

        public static async Task<List<DrinkingFriend>> GetAsync(bool force = false)
        {
            if (MyPub() is not { } pub) return new();
            return await AtAsync(pub.Id, force);
        }

        /// <summary>Kámoši, kteří teď sedí v dané hospodě (i když tam nejsem já).</summary>
        public static async Task<List<DrinkingFriend>> AtAsync(string pubId, bool force = false)
        {
            var all = await FriendsNow.GetAsync(force: force);
            return all.Where(f => f.PubId == pubId).ToList();
        }

        // dnešní lístky kámošů: 1 čtení za kámoše, drží se 2 min (Kámoši se překreslují vícekrát)
        private static readonly Dictionary<string, (DateTime At, Models.DailyDrinksModel? Daily)> DailyCache = new();

        public static async Task<Models.DailyDrinksModel?> DailyOfAsync(DrinkingFriend f, bool force = false)
        {
            var key = f.Uid + "_" + f.PubDayNow.ToString("yyyy-MM-dd");
            if (!force && DailyCache.TryGetValue(key, out var c) && DateTime.UtcNow - c.At < TimeSpan.FromMinutes(2)) return c.Daily;
            var d = await new FirestoreService().GetDailyDrinks(f.Uid, f.PubDayNow);
            DailyCache[key] = (DateTime.UtcNow, d);
            return d;
        }

        /// <summary>
        /// „Dnes tu byli i …“: kámoši, kteří dnes v hospodě pili (počítá server z UserDays). Vrací přezdívky
        /// (moje přezdívky pro ně), bez těch, kdo tu sedí teď (exclude). Prázdné = nikdo / nejde zjistit.
        /// </summary>
        public static async Task<List<string>> VisitedTodayAsync(string pubId, IEnumerable<string> exclude)
        {
            var token = await AuthSession.GetTokenAsync();
            var body = new System.Text.Json.Nodes.JsonObject
            {
                ["data"] = new System.Text.Json.Nodes.JsonObject { ["pubId"] = pubId, ["day"] = FirestoreService.IsoDay(UserSession.CurrentPubDay) }
            };
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://europe-west10-dezolati.cloudfunctions.net/pubToday")
            {
                Content = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            using var resp = await Http.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return new();
            var root = System.Text.Json.Nodes.JsonNode.Parse(await resp.Content.ReadAsStringAsync());
            var skip = exclude.Append(AuthSession.Uid ?? "").ToHashSet();
            var known = FriendsNow.KnownFriends() ?? new();
            return (root?["result"]?["uids"] as System.Text.Json.Nodes.JsonArray ?? new())
                .Select(n => n?.GetValue<string>())
                .Where(u => u != null && !skip.Contains(u))
                .Select(u => FriendAliases.Display(u!, known.TryGetValue(u!, out var nick) ? nick : null) ?? "?")
                .ToList();
        }

        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

        /// <summary>
        /// „dohromady 14 piv, 3 panáky“ – co se dnes vypilo v hospodě: součet serverových počítadel (Users.Tally*)
        /// všech, kdo tam teď sedí (i já, když hlásím hospodu). Bez čtení navíc. null = nic.
        /// </summary>
        public static async Task<string?> TotalAsync(string pubId)
        {
            var here = (await FriendsNow.GetAsync(includeMe: true))
                .Where(f => f.PubId == pubId && f.PubTally != null).Select(f => f.PubTally!.Value).ToList();
            int pivo = here.Sum(t => t.Pivo), vino = here.Sum(t => t.Vino), panaky = here.Sum(t => t.Panaky), michacky = here.Sum(t => t.Michacky);
            return pivo + vino + panaky + michacky == 0 ? null : "dohromady " + Cz.Souhrn(pivo, vino, panaky, michacky);
        }
    }

    /// <summary>Nakreslená hospoda na lístku (75 × 70) – appka přes SceneDrawable, web do SVG. Nápis HOSPODA se dává zvlášť písmem.</summary>
    public static class PubIcon
    {
        public const double W = 75, H = 70;
        /// <summary>Cedule nad dveřmi (pro nápis): střed a velikost.</summary>
        public const double BoardX = 33.3, BoardY = 27.1, BoardW = 32, BoardH = 8.4;

        private const string Ink = "#1E1E2A", Paper = "#F5F5DD", Light = "#F3D27A";

        public static List<SceneNode> Build()
        {
            SPath S(string d, double w, double op = 1, string? fill = null) => new(d, Fill: fill, Stroke: Ink, StrokeWidth: w, StrokeOpacity: op, Round: true);
            return new()
            {
                S("M 5 27 L 33 7.5 L 62 26.5", 2.6),                                     // střecha
                S("M 7.5 25.5 L 33.5 9.8 L 59 25", 1.1, 0.55),
                S("M 47 16 L 47 8.5 L 52.5 8.5 L 52.5 20", 1.8),                          // komín
                S("M 48.5 5.5 Q 50.5 2.5 52.5 4.5 Q 54.5 1.5 56.5 4.5", 1.1, 0.6),      // kouř
                S("M 11 25 L 10.5 61 M 56 24.5 L 56.6 61", 2.2),                          // zdi
                S("M 4 61.5 Q 33 60 63 61.8", 2.4),                                        // zem
                S("M 27 61 L 27 44 Q 33.5 38 40 44 L 40 61", 1.9, 1, "#C49A6C"),          // dveře
                new SPath(SceneKit.Ellipse(37, 53, 0.9, 0.9), Fill: Ink),
                S(SceneKit.Rect(15, 33, 8.5, 8), 1.6, 1, Light),                           // okna
                S("M 19.2 33 L 19.2 41 M 15 37 L 23.5 37", 1),
                S(SceneKit.Rect(44, 33, 8.5, 8), 1.6, 1, Light),
                S("M 48.2 33 L 48.2 41 M 44 37 L 52.5 37", 1),
                S("M 17.5 23 L 49 22.7 L 49.4 31.2 L 17.2 31.5 Z", 1.4, 1, Paper),       // cedule HOSPODA
                S("M 56.5 31 L 70.5 31", 1.8),                                             // vývěsní štít s půllitrem
                S("M 59 31 L 59 33.5 M 69 31 L 69 33.5", 1),
                S(SceneKit.Rect(57, 33.5, 14.5, 15), 1.5, 1, Paper),
                S(SceneKit.Rect(59.8, 37, 6.5, 9.5), 1.2, 1, "#F0B43C"),
                S("M 59.5 37.4 Q 60.7 34.8 62.9 36 Q 64.5 34.2 66.5 36.6", 1.3, 1, "#FFFFFF"),
                S("M 66.3 38.6 Q 69.5 41 66.3 44.2", 1.2),
                S("M 61.8 39 L 61.8 44.5 M 64.2 39 L 64.2 44.5", 0.7, 0.6)
            };
        }
    }
}
