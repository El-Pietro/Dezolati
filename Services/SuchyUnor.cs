using System.Globalization;
using System.Text.Json.Nodes;

namespace Dezolati.Services
{
    /// <summary>Účastník Suchého února. OutDay = hospodský den, kdy vypadl (zapisuje server), null = drží.</summary>
    public sealed record SuchyEntry(string Uid, string Nick, DateTime? JoinedAt, DateTime? OutDay);

    /// <summary>
    /// Suchý únor: výzva mezi kámoši (celá appka v jednom dokumentu Challenges/suchy-unor-{rok} = 1 čtení).
    /// Přidat se jde do 1. 2. včetně, vypadne se prvním únorovým zápisem (functions/index.js checkSuchyUnor,
    /// kámošům přijde oznámení). V Kámoších je od ledna do 7. 3.
    /// </summary>
    public static class SuchyUnor
    {
        private static readonly CultureInfo Cs = new("cs-CZ");
        private static (DateTime At, int Year, List<SuchyEntry> List)? _cache;
        private const string KeyJoined = "suchy_joined_";
        private const string KeyOut = "suchy_out_";
        private const string KeyStats = "suchy_stats_";

        /// <summary>Pro widget (bez čtení): přihlášený? vypadl kdy? kolik drží v appce (z posledního načtení).</summary>
        public static (bool Joined, bool Out, int Holding, int Total) LocalState(int year)
        {
            var s = Preferences.Get(KeyStats + year, "").Split('/');
            int.TryParse(s.ElementAtOrDefault(0), out var h);
            int.TryParse(s.ElementAtOrDefault(1), out var t);
            return (Preferences.Get(KeyJoined + year, false), Preferences.Get(KeyOut + year, false), h, t);
        }

        /// <summary>Kolikátý den února teď je (1–28/29), 0 = ještě nezačal.</summary>
        public static int DayOfChallenge(int year)
        {
            var today = UserSession.CurrentPubDay.Date;
            return today < Start(year) ? 0 : Math.Min((today - Start(year)).Days + 1, DateTime.DaysInMonth(year, 2));
        }

        /// <summary>Rok výzvy, která se teď ukazuje (leden – 7. 3.), jinak null.</summary>
        public static int? ActiveYear
        {
            get
            {
                var t = DateTime.Now;
                return t.Month <= 2 || (t.Month == 3 && t.Day <= 7) ? t.Year : null;
            }
        }

        private static DateTime Start(int year) => new(year, 2, 1);
        private static DateTime End(int year) => new(year, 2, DateTime.DaysInMonth(year, 2));

        /// <summary>Přihlásit se jde do konce 1. 2. (hospodský den).</summary>
        public static bool JoinOpen(int year) => UserSession.CurrentPubDay.Date <= Start(year);
        public static bool Started(int year) => UserSession.CurrentPubDay.Date >= Start(year);
        public static bool Finished(int year) => UserSession.CurrentPubDay.Date > End(year);

        private static string DocPath(int year) => $"Challenges/suchy-unor-{year}";

        public static async Task<List<SuchyEntry>> GetAsync(int year, bool force = false)
        {
            if (!force && _cache is { } c && c.Year == year && DateTime.UtcNow - c.At < TimeSpan.FromMinutes(5)) return c.List;
            var list = new List<SuchyEntry>();
            var doc = await FirestoreRest.GetAsync(DocPath(year));
            if (doc?.Fields["P"]?["mapValue"]?["fields"] is JsonObject p)
            {
                foreach (var (uid, node) in p)
                {
                    if (node?["mapValue"]?["fields"] is not JsonObject f) continue;
                    var joined = f["J"]?["timestampValue"]?.GetValue<string>();
                    var o = f["O"]?["stringValue"]?.GetValue<string>();
                    list.Add(new SuchyEntry(uid, f["N"]?["stringValue"]?.GetValue<string>() ?? "?",
                        joined == null ? null : DateTime.Parse(joined, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal),
                        o != null && DateTime.TryParseExact(o, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var od) ? od : null));
                }
            }
            _cache = (DateTime.UtcNow, year, list);
            Preferences.Set(KeyStats + year, $"{list.Count(e => e.OutDay == null)}/{list.Count}");   // widget: „v appce drží 5 z 8“
            WidgetHook.Changed();
            if (list.FirstOrDefault(e => e.Uid == AuthSession.Uid) is { } mine)
            {
                Preferences.Set(KeyJoined + year, true);
                if (mine.OutDay != null) Preferences.Set(KeyOut + year, true);
            }
            return list;
        }

        /// <summary>Přidat se (jen sám za sebe; odhlásit se nejde).</summary>
        public static async Task JoinAsync(int year)
        {
            if (AuthSession.Uid is not string me) throw new InvalidOperationException("Nejsi přihlášený.");
            await UserSession.EnsureReadyAsync();
            var nick = UserSession.Profile?.Nickname ?? AuthSession.DisplayName ?? "?";
            if (nick.Length > 40) nick = nick[..40];
            var path = $"P.`{me}`";
            var fields = new Dictionary<string, object?> { ["P"] = new Dictionary<string, object?> { [me] = new Dictionary<string, object?> { ["N"] = nick } } };
            var exists = await FirestoreRest.GetAsync(DocPath(year)) != null;
            if (!exists)
            {
                try
                {
                    await FirestoreRest.CommitAsync(new[] { FirestoreRest.SetWrite(DocPath(year), fields, mustNotExist: true, serverTime: new[] { $"{path}.J" }) });
                    Preferences.Set(KeyJoined + year, true);
                    _cache = null;
                    return;
                }
                catch (FirestoreException ex) when (ex.IsAlreadyExists) { /* někdo ho založil mezitím → přidat se do něj */ }
            }
            Preferences.Set(KeyJoined + year, true);
            // dokument už je → přidat jen svůj klíč (pravidla hlídají, že se nesahá na ostatní)
            await FirestoreRest.CommitAsync(new[] { FirestoreRest.SetWrite(DocPath(year), fields, mask: new[] { $"{path}.N" }, serverTime: new[] { $"{path}.J" }) });
            _cache = null;
        }

        /// <summary>Kolik dní drží (do dneška / do konce února / do vypadnutí).</summary>
        public static int DaysHeld(SuchyEntry e, int year)
        {
            var today = UserSession.CurrentPubDay.Date;
            if (today < Start(year)) return 0;
            var last = e.OutDay?.AddDays(-1) ?? (today > End(year) ? End(year) : today);
            return Math.Max(0, (last - Start(year)).Days + 1);
        }

        /// <summary>„drží 12 dní“, „💀 vypadl(a) 5. 2.“, „🏆 vydržel(a) celý únor“, před startem „přihlášen(a)“.</summary>
        public static string Status(SuchyEntry e, int year)
        {
            if (e.OutDay is DateTime o) return $"💀 vypadl(a) {o.ToString("d. M.", Cs)}";
            if (!Started(year)) return "přihlášen(a)";
            if (Finished(year)) return "🏆 vydržel(a) celý únor";
            var n = DaysHeld(e, year);
            return n == 0 ? "drží od dneška" : $"drží {Cz.Plural(n, "den", "dny", "dní")}";
        }

        /// <summary>Pořadí: kdo drží nahoře, pak podle toho, jak dlouho vydržel.</summary>
        public static List<SuchyEntry> Ranked(IEnumerable<SuchyEntry> list, int year) => list
            .OrderBy(e => e.OutDay == null ? 0 : 1)
            .ThenByDescending(e => DaysHeld(e, year))
            .ThenBy(e => e.Nick, StringComparer.CurrentCultureIgnoreCase).ToList();

        /// <summary>
        /// Zápis teď by mě vyřadil (přihlášený, únor, ještě držím)? Bez čtení – podle toho, co ví telefon.
        /// Po potvrzení zavolat <see cref="MarkOut"/>.
        /// </summary>
        public static bool WouldDropOut =>
            ActiveYear is int y && Started(y) && !Finished(y)
            && Preferences.Get(KeyJoined + y, false) && !Preferences.Get(KeyOut + y, false);

        public static string DropOutQuestion => "Držíš Suchý únor. Když si teď něco zapíšeš, vypadneš – a kámoši se to dozví. Fakt?";

        public static void MarkOut()
        {
            if (ActiveYear is int y) Preferences.Set(KeyOut + y, true);
            _cache = null;
            WidgetHook.Changed();
        }
    }
}
