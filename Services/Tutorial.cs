namespace Dezolati.Services
{
    /// <summary>Jeden lístek tutoriálu: nadpis, krátký text a co se má nakreslit jako náhled (každá platforma po svém).</summary>
    public sealed record TutorialStep(string Title, string Text, string Preview);

    /// <summary>
    /// „Ukázat, jak to funguje“ u novinek: pár lístků za sebou (Další / Přeskočit) ke každé verzi.
    /// Náhledy: „pub“ hospoda na lístku, „friends“ Kámoši podle hospod, „listek“ nový hlavní lístek.
    /// </summary>
    public static class Tutorial
    {
        private static readonly Dictionary<string, TutorialStep[]> Steps = new()
        {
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
