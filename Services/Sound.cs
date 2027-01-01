namespace Dezolati.Services
{
    /// <summary>Krátké zvuky (otevření piva při připíjení). Přehrávač dosadí platforma (Android / web).</summary>
    public static class Sound
    {
        public const string Pivo = "pivo";

        /// <summary>Přehraje zvuk podle jména (Android: Resources/raw, web: wwwroot/sounds).</summary>
        public static Action<string>? Player { get; set; }

        private static DateTime last = DateTime.MinValue;

        /// <summary>„Připít všem“ = víc připití naráz → zvuk jen jednou (ne dřív než za 3 s).</summary>
        public static void Play(string name)
        {
            var now = DateTime.UtcNow;
            if (now - last < TimeSpan.FromSeconds(3)) return;
            last = now;
            try { Player?.Invoke(name); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Zvuk {name}: {ex.Message}"); }
        }
    }
}
