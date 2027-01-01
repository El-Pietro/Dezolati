using System.Globalization;
using System.Text.Json;
using Dezolati.Models;

namespace Dezolati.Services
{
    /// <summary>Jedna karta ročního souhrnu.</summary>
    public sealed record RocenkaCard(string Title, string Text);

    /// <summary>
    /// Roční souhrn „Dezoláti 2026“: z vlastních DailyDrinks za rok (čtení = dny s pitím, jednou – pak v telefonu),
    /// hospoda roku z UserPubStats (podle návštěv), parťák z Together, jména z adresáře. Ukáže se jednou v lednu
    /// po spuštění, pak je ve statistikách (leden–únor). Data jsou od 1. 10. 2026 → rok 2026 se přiznává „od října“.
    /// </summary>
    public static class Rocenka
    {
        private static readonly CultureInfo Cs = new("cs-CZ");
        private const string KeySeen = "rocenka_seen_";

        /// <summary>Za jaký rok souhrn teď nabízet (leden–únor = loňský), jinak null.</summary>
        public static int? OfferedYear => DateTime.Now.Month <= 2 ? DateTime.Now.Year - 1 : null;

        /// <summary>Po spuštění jednou za rok (jen v lednu).</summary>
        public static bool ShouldAutoShow(int year) =>
            DateTime.Now.Month == 1 && DateTime.Now.Year == year + 1 && !Preferences.Get(KeySeen + year, false);

        public static void MarkSeen(int year) => Preferences.Set(KeySeen + year, true);

        private sealed record DayDto(DateTime Day, int Pivo, int Vino, int Panaky, int Michacky, int Kc);

        /// <summary>Karty souhrnu, null = za ten rok nic zapsáno.</summary>
        public static async Task<List<RocenkaCard>?> BuildAsync(string uid, int year)
        {
            var days = await LoadDaysAsync(uid, year);
            if (days.Count == 0) return null;

            int pivo = days.Sum(d => d.Pivo), vino = days.Sum(d => d.Vino), panaky = days.Sum(d => d.Panaky), mich = days.Sum(d => d.Michacky);
            var kc = days.Sum(d => d.Kc);
            var total = pivo + vino + panaky + mich;
            var first = days.Min(d => d.Day);
            var cards = new List<RocenkaCard>();

            // výběr hlášky: podle čísel (prahy) a uživatele (stabilně) → kámoši se stejnými čísly mají jiné texty
            string P(string key, params string[] options) => options[Seed(uid + key) % options.Length];

            // 1) celkem
            var since = first.Year == year && first > new DateTime(year, 1, 10)
                ? P("since",
                    $"Zapisuješ od {first.ToString("d. M.", Cs)}, takže tvůj rok {year} začal až {MonthFrom(first)}. Nevadí, stihl(a) jsi to dohnat.",
                    $"Lístek vedeš od {first.ToString("d. M.", Cs)}. Co bylo předtím, ví jen tvoje játra.",
                    $"Rok {year} ti začal {MonthFrom(first)} – dřív jsi pil(a) načerno.") + "\n\n"
                : "";
            var lines = new List<string>();
            if (pivo > 0) lines.Add($"🍺 {Cz.Piva(pivo)}");
            if (vino > 0) lines.Add($"🍷 {Cz.Plural(vino, "víno", "vína", "vín")}");
            if (panaky > 0) lines.Add($"🥃 {Cz.Plural(panaky, "panák", "panáky", "panáků")}");
            if (mich > 0) lines.Add($"🍹 {Cz.Plural(mich, "míchačka", "míchačky", "míchaček")}");
            var perDay = total / (double)Math.Max(1, days.Count);
            var verdict = perDay >= 6 ? P("v6", "Na den s pitím průměrně přes šest kousků. Jako bys byl(a) pořád na svatbě.",
                                              "Přes šest kousků na večer. Hospodský ti jistě posílá přání k Vánocům.",
                                              "Šest a víc na večer – tohle už není koníček, to je disciplína.")
                : perDay >= 3 ? P("v3", "Tak tři až pět na večer. Poctivý střed, nikdo se za tebe nemusí stydět.",
                                        "Pár piv na večer – přesně tolik, kolik se vejde do „jen na jedno“.",
                                        "Průměr jak z učebnice hospodské statistiky.")
                : P("v1", "Jeden dva kousky na večer. Skoro abstinent, jen to nikomu neříkej.",
                          "Piješ s mírou. Podezřelé, ale budiž.",
                          "Na večer tak jedno, dvě. Tvoje játra tě mají ráda.");
            cards.Add(new($"Tvůj rok {year} 🍻", since + string.Join("\n", lines) +
                $"\n\nCelkem {Cz.Plural(total, "kousek", "kousky", "kousků")} za {Cz.Plural(days.Count, "den", "dny", "dní")} s pitím. {verdict}"));

            // 2) v litrech (+ útrata)
            var litres = pivo * 0.5 + vino * 0.2 + panaky * 0.04 + mich * 0.3;
            var pivoL = pivo * 0.5;
            var compare = pivoL >= 50
                ? P("l50", $"To je {Cz.Plural((int)Math.Round(pivoL / 50), "celý sud", "celé sudy", "celých sudů")} piva (50 l).",
                           $"Kdyby to teklo najednou, vystačí to na {Cz.Plural((int)Math.Round(pivoL / 150), "vanu", "vany", "van")} (150 l).",
                           $"To je zhruba {Cz.Plural((int)Math.Round(pivoL / 50), "sud", "sudy", "sudů")} – pivovar o tobě ví.")
                : pivoL >= 10
                ? P("l10", $"To je {Cz.Plural((int)Math.Round(pivoL / 10), "kýbl", "kýble", "kýblů")} piva (10 l).",
                           $"Do sudu to ještě nedotáhlo, ale {Cz.Plural((int)Math.Round(pivoL / 10), "kýbl", "kýble", "kýblů")} by se naplnil(y).",
                           $"Zhruba {Cz.Plural((int)Math.Round(pivoL), "litr", "litry", "litrů")} piva. Kanystr by se neztratil.")
                : P("l0", "Na sud to zatím není, ale máš celý rok před sebou.",
                          "Pár litrů. To ve Velkých Popovicích ani nepoznají.",
                          "Skromné. Pivo v ČR se ti smutně dívá do očí.");
            var money = kc > 0
                ? "\n\n" + P("kc", $"Utratil(a) jsi zhruba {kc.ToString("N0", Cs)} Kč. Za to by byla… no, radši nepočítej.",
                                  $"Nechal(a) jsi v hospodách asi {kc.ToString("N0", Cs)} Kč. Hospodský si koupil nové pípy.",
                                  $"Útrata kolem {kc.ToString("N0", Cs)} Kč. Investice do kultury.")
                : "";
            cards.Add(new("V litrech", $"Dohromady {litres.ToString("0.#", Cs)} l tekutin, z toho {pivoL.ToString("0.#", Cs)} l piva.\n{compare}{money}"));

            // 3) hospoda roku (podle návštěv)
            try
            {
                var pub = (await new FirestoreService().GetPubStats(uid)).FirstOrDefault();
                if (pub != null && pub.Visits > 0)
                {
                    var note = pub.Visits >= 20 ? P("h20", "Asi by ti tam měli dát vlastní půllitr.", "Tam už máš určitě svoji židli.", "Hospodský tě zná líp než vlastní rodina.")
                        : pub.Visits >= 6 ? P("h6", "Slušná štamgastská kariéra.", "Obsluha už ví, co si dáš, dřív než dosedneš.", "Skoro jako druhý obývák.")
                        : P("h1", "Věrný, i když ne zas tak často.", "Pár návštěv, ale láska je láska.", "Začátek krásného přátelství.");
                    cards.Add(new("Hospoda roku 🏆", $"{pub.Name ?? "?"}\n\n{Cz.Plural(pub.Visits, "návštěva", "návštěvy", "návštěv")}, " +
                        $"{Cz.Plural(pub.Count, "kousek", "kousky", "kousků")}. {note}"));
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Ročenka hospoda: {ex.Message}"); }

            // 4) parťák roku (společné večery)
            try
            {
                var together = await Together.GetAsync();
                var best = together.OrderByDescending(kv => kv.Value.Count).FirstOrDefault();
                if (best.Key != null && best.Value.Count > 0)
                {
                    var dir = await NickDirectory.GetAsync();
                    var nick = dir.TryGetValue(best.Key, out var e) ? e.Nick : "kámoš";
                    var note = best.Value.Count >= 10 ? P("p10", "Kdo z vás koho kazí, necháme na vás.", "To už je skoro vztah.", "Měli byste si pořídit společný účet v hospodě.")
                        : P("p1", "Začíná to slibně.", "Pěkné, ale jde to i častěji.", "Na parťáka roku stačilo. Letos přidejte.");
                    cards.Add(new("Parťák roku 🍻", $"{nick}\n\n{Cz.Plural(best.Value.Count, "společný večer", "společné večery", "společných večerů")}. {note}"));
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Ročenka parťák: {ex.Message}"); }

            // 5) série a sucho (od prvního zápisu do konce roku / dneška)
            var set = days.Select(d => d.Day.Date).ToHashSet();
            var end = new DateTime(year, 12, 31);
            if (DateTime.Today < end) end = DateTime.Today;
            int streak = 0, bestStreak = 0, dry = 0, bestDry = 0;
            for (var d = first.Date; d <= end; d = d.AddDays(1))
            {
                if (set.Contains(d)) { streak++; dry = 0; } else { dry++; streak = 0; }
                bestStreak = Math.Max(bestStreak, streak);
                bestDry = Math.Max(bestDry, dry);
            }
            var streakNote = bestStreak >= 7 ? P("s7", "Týden v kuse. Respekt i obavy.", "To už je pracovní nasazení.", "Sedm dní v kuse – hospoda tě měla na výplatní pásce?")
                : bestStreak >= 3 ? P("s3", "Prodloužený víkend, jak má být.", "Slušná štafeta.", "Tři dny a víc – klasika.")
                : P("s1", "Rozumně s přestávkami.", "Žádné maratony.", "Sprinter, ne maratonec.");
            var dryNote = bestDry == 0 ? P("d0", "Sucho žádné. Játra se ozvou sama.", "Ani den pauzy. Suchý únor bude bolet.", "Den bez čárky jsi nezažil(a).")
                : bestDry >= 14 ? P("d14", "Játra děkují.", "To byla dovolená, nebo antibiotika?", "Dlouhá pauza – aspoň jsi ušetřil(a).")
                : P("d1", "Krátké pauzy na nadechnutí.", "Játra měla aspoň chvilku klid.", "Taková normální přestávka.");
            cards.Add(new("Série", $"Nejdelší série: {Cz.Plural(bestStreak, "den", "dny", "dní")} v kuse. {streakNote}" +
                (bestDry > 0 ? $"\nNejdelší sucho: {Cz.Plural(bestDry, "den", "dny", "dní")} bez kapky. {dryNote}" : $"\n{dryNote}")));

            // 6) oblíbený den v týdnu
            var fav = days.GroupBy(d => d.Day.DayOfWeek).Select(g => (Dow: g.Key, Count: g.Count(), Sum: g.Sum(x => x.Pivo + x.Vino + x.Panaky + x.Michacky)))
                .OrderByDescending(x => x.Sum).ThenByDescending(x => x.Count).First();
            var dayNote = fav.Dow switch
            {
                DayOfWeek.Friday => P("df", "Jak originální.", "Pátek je pátek, co nadělat.", "Celý týden se těšíš jen na tohle, že?"),
                DayOfWeek.Saturday => P("ds", "Sobota, klasika.", "Víkendový válečník.", "Sobotní hrdina."),
                DayOfWeek.Sunday => P("dn", "Neděle? Pondělí tě musí nenávidět.", "Nedělní mše u pípy.", "Kdo v neděli pije, v pondělí trpí."),
                DayOfWeek.Monday => P("dm", "V pondělí! To chce odvahu.", "Pondělí ti nevadí, zjevně.", "Začínáš týden zostra."),
                _ => P("dw", "Aspoň nejsi otrok víkendu.", "Všední den – pravý štamgast.", "Kdo by čekal na víkend, že?")
            };
            cards.Add(new("Oblíbený den", $"Nejvíc piješ {InDay(fav.Dow)} – dohromady {Cz.Plural(fav.Sum, "kousek", "kousky", "kousků")}. {dayNote}"));

            // 7) závěr
            cards.Add(new($"Na zdraví {year + 1}! 🍻", P("end",
                $"Tak ať je rok {year + 1} aspoň tak vydatný. Nebo trochu míň, ať máš na nájem.",
                $"V roce {year + 1} hlavně zdraví. A žízeň.",
                $"Rok {year + 1} – nový lístek, staré zvyky.")));
            return cards;
        }

        /// <summary>Text ke sdílení (bez emoji navíc, ať se vejde do zprávy).</summary>
        public static string ShareText(int year, List<RocenkaCard> cards) =>
            $"Můj rok {year} v Dezolátech 🍻\n\n" + string.Join("\n\n", cards.Take(cards.Count - 1).Select(c => $"{c.Title}\n{c.Text}")) +
            "\n\nhttps://el-pietro.github.io/Dezolati/";

        /// <summary>Stabilní hash (string.GetHashCode je v každém spuštění jiný).</summary>
        private static int Seed(string s)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (var c in s) h = (h ^ c) * 16777619;
                return (int)(h & 0x7FFFFFFF);
            }
        }

        /// <summary>Řádky obrázku ke sdílení: (text, styl) – 0 nadpis, 1 nadpis karty, 2 text, 3 patička. Zalamuje platforma.</summary>
        public static List<(string Text, int Style)> ImageLines(int year, List<RocenkaCard> cards)
        {
            var list = new List<(string, int)> { ($"Můj rok {year} v Dezolátech 🍻", 0) };
            foreach (var c in cards.Take(cards.Count - 1))
            {
                list.Add((c.Title, 1));
                foreach (var line in c.Text.Split('\n').Where(l => l.Trim().Length > 0)) list.Add((line, 2));   // prázdné řádky = mezery řeší kresba
            }
            list.Add(("el-pietro.github.io/Dezolati", 3));
            return list;
        }

        private static string MonthFrom(DateTime d) => d.Month switch
        {
            1 => "v lednu", 2 => "v únoru", 3 => "v březnu", 4 => "v dubnu", 5 => "v květnu", 6 => "v červnu",
            7 => "v červenci", 8 => "v srpnu", 9 => "v září", 10 => "v říjnu", 11 => "v listopadu", _ => "v prosinci"
        };

        private static string InDay(DayOfWeek d) => d switch
        {
            DayOfWeek.Monday => "v pondělí", DayOfWeek.Tuesday => "v úterý", DayOfWeek.Wednesday => "ve středu",
            DayOfWeek.Thursday => "ve čtvrtek", DayOfWeek.Friday => "v pátek", DayOfWeek.Saturday => "v sobotu", _ => "v neděli"
        };

        /// <summary>Dny s pitím za rok. Uzavřený rok se drží v telefonu (nic se nemění), běžící se čte znovu.</summary>
        private static async Task<List<DayDto>> LoadDaysAsync(string uid, int year)
        {
            var key = $"rocenka_{uid}_{year}";
            var closed = DateTime.Now.Year > year && DateTime.Now > new DateTime(year + 1, 1, 1, 6, 0, 0);   // po 6:00 1. 1. je den uzavřený
            if (closed && Preferences.Get(key, "") is { Length: > 0 } json)
            {
                try { return JsonSerializer.Deserialize<List<DayDto>>(json) ?? new(); } catch { }
            }
            var docs = await FirestoreRest.QueryAsync("DailyDrinks", new[]
            {
                Filter.Eq("UserId", uid),
                Filter.Gte("Day", FirestoreService.IsoDay(new DateTime(year, 1, 1))),
                Filter.Lt("Day", FirestoreService.IsoDay(new DateTime(year + 1, 1, 1)))
            });
            var list = docs.Select(FirestoreService.ToDaily)
                .Where(d => d.Pivo + d.Vino + d.Panaky + d.Michacky > 0)
                .Select(d => new DayDto(d.Day.Date, d.Pivo, d.Vino, d.Panaky, d.Michacky, d.Kc ?? 0))
                .OrderBy(d => d.Day).ToList();
            if (closed) Preferences.Set(key, JsonSerializer.Serialize(list));
            return list;
        }
    }
}
