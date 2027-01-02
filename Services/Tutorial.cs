namespace Dezolati.Services
{
    /// <summary>Jeden lístek tutoriálu: nadpis, krátký text a co se má nakreslit jako náhled (každá platforma po svém).</summary>
    public sealed record TutorialStep(string Title, string Text, string Preview);

    /// <summary>
    /// „Ukázat, jak to funguje“ u novinek: pár lístků za sebou (Další / Přeskočit) ke každé verzi.
    /// Náhledy: „pub“ hospoda na lístku, „friends“ Kámoši podle hospod, „listek“ nový hlavní lístek,
    /// 3.16: „akce“ stránka Akce, „zabavy“, „suchy“ Suchý únor, „rocenka“, „widget“, „global“ celkové statistiky, „misc16“ drobnosti.
    /// </summary>
    public static class Tutorial
    {
        private static readonly Dictionary<string, TutorialStep[]> Steps = new()
        {
            ["3.16"] = new[]
            {
                new TutorialStep("Nová stránka Akce 🎉",
                    "Na hlavním lístku přibylo nahoře tlačítko Akce. Je tam všechno, co se kolem pití děje: zábavy a plesy v okolí, Suchý únor a pozvánky do hospody. Přátelé tak zůstali jen kámošům.",
                    "akce"),
                new TutorialStep("🎸 Zábavy v okolí",
                    "Appka každý den projede weby kapel a ukáže, kde v okolí hrají – plesy, zábavy, hody. Ve Všech zábavách si vyfiltruješ termín, vzdálenost i kapely. Ťukni na akci: detail, mapa a uložení na mapu. V pátek ti appka připomene, co je o víkendu.",
                    "zabavy"),
                new TutorialStep("🏜️ Suchý únor",
                    "V Akcích se do konce ledna přihlásíš. Od 1. 2. kdo si cokoli zapíše, vypadne – a kámoši dostanou oznámení. Odhlásit se nejde, tak si to rozmysli. Ťukni na nadpis a uvidíš, jak drží celá appka.",
                    "suchy"),
                new TutorialStep("Tvůj rok 2026 🍻",
                    "Co všechno jsi vypil(a), hospoda a parťák roku, nejdelší série. V lednu ho najdeš ve svých statistikách a pošleš ho kámošům jako obrázek.",
                    "rocenka"),
                new TutorialStep("Lístek na ploše",
                    "V appce pro Android si podrž plochu → Widgety → Dezoláti. Lístek s čárkami, tlačítka 🍺 🍷 🥃 🍹, mini pivo, promile, Suchý únor i kdo z kámošů pije – zapíšeš bez otevírání appky.",
                    "widget"),
                new TutorialStep("Celkové statistiky 🌍",
                    "Ve svých statistikách ťukni na „Celkové statistiky“: síň slávy celé appky (týden, měsíc, celkem), alkoholik dne, kdy se nejvíc pije a nejoblíbenější hospody. Přepneš i na „Jen kámoši“. Kdo nechce být v žebříčku jménem, vypne to v Nastavení.",
                    "global"),
                new TutorialStep("A ještě…",
                    "Připíjení teď zní jako otevřené pivo. Nejčastější hospody se řadí podle návštěv, ne podle vypitého. A na webu chodí připomínka „Už 30 minut nic?“ – zapneš ji v Nastavení. Hospoda, kterou jsi přidal(a) a pak se objevila v mapě, se s ní sama spojí.",
                    "misc16"),
            },
            ["3.15"] = new[]
            {
                new TutorialStep("Kdo s tebou sedí",
                    "Když s tebou v hospodě sedí kámoši, objeví se vlevo nahoře na lístku hospoda s číslem. Ťukni na ni: uvidíš, co kdo tady vypil, kdo tu dnes byl a už odešel, a připiješ všem naráz.",
                    "pub"),
                new TutorialStep("Kámoši podle hospod",
                    "V Kámoších jsou pijáci seřazení podle hospod. Pod názvem je, kolik se tam dnes dohromady vypilo, a ťuknutím na název uvidíš, kdo tam sedí. „Připít všem“ připije každému tím, co pije.",
                    "friends"),
                new TutorialStep("Nejlepší přátelé",
                    "Appka počítá společné večery – den, kdy jste spolu pili ve stejné hospodě, nebo třeba na lavičce kousek od sebe. V Kámoších vidíš, s kým nejčastěji, ťuknutím celé pořadí.",
                    "best"),
                new TutorialStep("Uklizený lístek",
                    "Počty jsou malým číslem u názvu, čárky hned vedle. Kde sedíš, promile a kdy budeš střízlivý jsou v jednom řádku nahoře.",
                    "listek"),
                new TutorialStep("Když GPS lítá",
                    "Ťukni na 📍 na lístku a vyber, kde sedíš – i na mapě. Platí celý večer, i když poloha skáče (✎ = vybráno ručně). Kdo chce pořád ručně, přepne v Nastavení „Poznávat hospodu“ na „Ručně“.",
                    "place"),
                new TutorialStep("Letecká mapa",
                    "V mapě hospod přepneš vlevo dole na leteckou – v Česku ostré ortofoto ČÚZK, v cizině satelit.",
                    "aerial"),
                new TutorialStep("A ještě…",
                    "Hospody jsou vidět i v zahraničí – katalog té země se do hodiny sám připraví. A ve hrách hráče podržíš a přetáhneš, ať je pořadí, jak sedíte u stolu.",
                    "misc"),
            },
        };

        /// <summary>Tutoriál k verzi („3.15“); null = k téhle verzi není.</summary>
        public static TutorialStep[]? For(string? version) =>
            version != null && Steps.TryGetValue(Short(version), out var s) ? s : null;

        /// <summary>Nejnovější tutoriál (pro tlačítko v Novinkách).</summary>
        public static (string Version, TutorialStep[] Steps) Latest() =>
            Steps.OrderByDescending(kv => Version.Parse(kv.Key)).Select(kv => (kv.Key, kv.Value)).First();

        private static string Short(string v) =>
            AppUpdater.ParseVersion(v) is { } p ? $"{p.Major}.{p.Minor}" : v;
    }
}
