namespace Dezolati.Services
{
    /// <summary>
    /// Web: jen to z AppUpdateru, co potřebují novinky (ReleaseNotes). Instalace aktualizací na webu není –
    /// nová verze se načte sama s novým buildem.
    /// </summary>
    public static class AppUpdater
    {
        public const string Repo = "El-Pietro/Dezolati";
        public static string ReleasesPage => $"https://github.com/{Repo}/releases";

        // User-Agent si prohlížeč doplní sám (ručně ho nastavit nesmí)
        internal static HttpClient GitHubHttp { get; } = new() { Timeout = TimeSpan.FromSeconds(20) };

        public static Version CurrentVersion => ParseVersion(AppInfo.WebVersion) ?? new Version(0, 0);

        /// <summary>„v3.1“, „3.1“, „3.1.0“ → Version(3,1). Neplatné → null. (Stejné jako v appce.)</summary>
        public static Version? ParseVersion(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var t = text.Trim().TrimStart('v', 'V');
            var end = 0;
            while (end < t.Length && (char.IsDigit(t[end]) || t[end] == '.')) end++;
            t = t[..end].Trim('.');
            if (t.Length == 0) return null;
            if (!t.Contains('.')) t += ".0";
            return Version.TryParse(t, out var v)
                ? new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0))
                : null;
        }
    }
}
