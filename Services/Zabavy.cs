using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dezolati.Services
{
    /// <summary>Jedna akce kapely (ples, zábava…) z jejich webu.</summary>
    public sealed record Zabava(
        [property: JsonPropertyName("band")] string Band,
        [property: JsonPropertyName("date")] string Date,
        [property: JsonPropertyName("time")] string? Time,
        [property: JsonPropertyName("place")] string? Place,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("town")] string? Town,
        [property: JsonPropertyName("lat")] double? Lat,
        [property: JsonPropertyName("lon")] double? Lon,
        [property: JsonPropertyName("url")] string? Url,
        [property: JsonPropertyName("ocr")] bool Ocr = false)
    {
        public DateTime Day => DateTime.ParseExact(Date, "yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// <summary>Stabilní klíč akce (uložené na mapě, odkaz z detailu).</summary>
        public string Key => $"{Band}|{Date}|{Town ?? Place}";
        public string Where => Town ?? Place ?? "?";
        public string What => string.IsNullOrWhiteSpace(Name) ? "akce" : Name!;
    }

    /// <summary>
    /// Zábavy v okolí: termíny kapel z jejich webů (GitHub Action zabavy.yml → zabavy.json u vydání „katalog“,
    /// web má kopii v data/). Stahuje se max. 2× denně, drží se v telefonu. Žádná čtení z databáze.
    /// </summary>
    public static class Zabavy
    {
        public static string Url { get; set; } = "https://github.com/El-Pietro/Dezolati/releases/download/katalog/zabavy.json";
        private const string KeyJson = "zabavy_json";
        private const string KeyAt = "zabavy_at";
        private const string KeyWeekend = "zabavy_vikend";
        private static readonly CultureInfo Cs = new("cs-CZ");
        private static List<Zabava>? _list;

        private sealed record Dto([property: JsonPropertyName("events")] List<Zabava>? Events);

        public static async Task<List<Zabava>> GetAsync()
        {
            var at = new DateTime(Preferences.Get(KeyAt, 0L), DateTimeKind.Utc);
            if (_list == null && Preferences.Get(KeyJson, "") is { Length: > 0 } cached) _list = Parse(cached);
            if (_list != null && DateTime.UtcNow - at < TimeSpan.FromHours(12)) return _list;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
                var json = await http.GetStringAsync(Url);
                _list = Parse(json);
                Preferences.Set(KeyJson, json);
                Preferences.Set(KeyAt, DateTime.UtcNow.Ticks);
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Zábavy: {ex.Message}"); }
            return _list ?? new();
        }

        private static List<Zabava> Parse(string json)
        {
            try { return JsonSerializer.Deserialize<Dto>(json)?.Events ?? new(); }
            catch { return new(); }
        }

        /// <summary>Odkud počítat vzdálenost: poslední poloha (2 dny), jinak domov; null = nevím (ukázat vše).</summary>
        public static (double Lat, double Lon)? Here => LastLocation.Get(TimeSpan.FromDays(2)) ?? HomePlace.Location;

        /// <summary>Akce od dneška do +days, do km od místa (bez polohy / bez souřadnic akce se bere všechno).</summary>
        public static List<(Zabava Z, double? Km)> Near(List<Zabava> all, int days, double km)
        {
            var today = DateTime.Today;
            var here = Here;
            return all.Where(z => z.Day >= today && z.Day <= today.AddDays(days))
                .Select(z => (z, Km: here is { } h && z.Lat is double la && z.Lon is double lo
                    ? (double?)PubCatalog.DistanceMeters(h.Lat, h.Lon, la, lo) / 1000 : null))
                .Where(x => x.Km == null || x.Km <= km)
                .OrderBy(x => x.z.Day).ThenBy(x => x.Km ?? 999).ToList();
        }

        /// <summary>„so 23. 1. 20:00 · Blansko – Skautský ples (Prorock)“</summary>
        public static string Line(Zabava z, double? km = null)
        {
            var day = z.Day.ToString("ddd d. M.", Cs);
            var what = string.Join(" – ", new[] { z.Town ?? z.Place, z.Name }.Where(s => !string.IsNullOrWhiteSpace(s)));
            return $"{day}{(z.Time != null ? " " + z.Time : "")} · {what} ({z.Band}){(km is double k && k >= 1 ? $" · {k:0} km" : "")}{(z.Ocr ? " *" : "")}";
        }

        // ---------------- filtry a uložené na mapě ----------------

        /// <summary>Kapely, které v seznamu jsou (pro filtr).</summary>
        public static List<string> Bands(List<Zabava> all) => all.Select(z => z.Band).Distinct().OrderBy(b => b, StringComparer.CurrentCultureIgnoreCase).ToList();

        private const string KeySaved = "zabavy_ulozene";
        private const string KeyHiddenBands = "zabavy_skryte_kapely";

        public static HashSet<string> Saved
        {
            get
            {
                try { return JsonSerializer.Deserialize<HashSet<string>>(Preferences.Get(KeySaved, "[]")) ?? new(); }
                catch { return new(); }
            }
        }

        public static bool IsSaved(Zabava z) => Saved.Contains(z.Key);

        /// <summary>Uložit / odebrat z mapy (jen v telefonu). Vrací nový stav.</summary>
        public static bool ToggleSaved(Zabava z)
        {
            var s = Saved;
            var on = !s.Remove(z.Key);
            if (on) s.Add(z.Key);
            Preferences.Set(KeySaved, JsonSerializer.Serialize(s));
            SavedChanged?.Invoke();
            return on;
        }

        public static event Action? SavedChanged;

        /// <summary>Uložené akce, které ještě neproběhly (a mají polohu).</summary>
        public static async Task<List<Zabava>> SavedUpcomingAsync()
        {
            var s = Saved;
            if (s.Count == 0) return new();
            return (await GetAsync()).Where(z => s.Contains(z.Key) && z.Day >= DateTime.Today && z.Lat != null && z.Lon != null).ToList();
        }

        public static async Task<Zabava?> FindAsync(string key) => (await GetAsync()).FirstOrDefault(z => z.Key == key);

        /// <summary>Kapely vypnuté ve filtru (pamatuje si telefon).</summary>
        public static HashSet<string> HiddenBands
        {
            get
            {
                try { return JsonSerializer.Deserialize<HashSet<string>>(Preferences.Get(KeyHiddenBands, "[]")) ?? new(); }
                catch { return new(); }
            }
            set => Preferences.Set(KeyHiddenBands, JsonSerializer.Serialize(value));
        }

        /// <summary>Filtr zábav: dní dopředu (0 = víkend), km (0 = bez omezení), bez skrytých kapel.</summary>
        public static List<(Zabava Z, double? Km)> Filter(List<Zabava> all, int days, double km, HashSet<string> hiddenBands)
        {
            var today = DateTime.Today;
            DateTime until;
            if (days == 0)
            {
                // „tento víkend“: do neděle (v neděli jen dnešek)
                var toSunday = ((int)DayOfWeek.Sunday - (int)today.DayOfWeek + 7) % 7;
                until = today.AddDays(toSunday);
            }
            else until = today.AddDays(days);
            var here = Here;
            return all.Where(z => z.Day >= today && z.Day <= until && !hiddenBands.Contains(z.Band))
                .Select(z => (z, Km: here is { } h && z.Lat is double la && z.Lon is double lo
                    ? (double?)PubCatalog.DistanceMeters(h.Lat, h.Lon, la, lo) / 1000 : null))
                .Where(x => km <= 0 || x.Km == null || x.Km <= km)
                .OrderBy(x => x.z.Day).ThenBy(x => x.z.Time ?? "99").ThenBy(x => x.Km ?? 999).ToList();
        }

        /// <summary>Detail akce jako text (mini karta).</summary>
        public static string Detail(Zabava z, double? km)
        {
            var when = z.Day.ToString("dddd d. M. yyyy", Cs) + (z.Time != null ? $", začátek {z.Time}" : "");
            var lines = new List<string> { $"🎸 Hraje: {z.Band}", $"📅 {when}", $"📍 {z.Place ?? z.Town ?? "?"}" };
            if (km is double k) lines.Add($"🚗 asi {k:0} km od tebe");
            if (z.Ocr) lines.Add("\n(přečteno z obrázku na webu kapely – může být nepřesné)");
            return string.Join("\n", lines);
        }

        public static string DayHeader(DateTime d) => d.ToString("dddd d. M.", Cs);

        /// <summary>Pátek od poledne a sobota: jednou za víkend „Tenhle víkend v okolí…“ (null = nic / už bylo).</summary>
        public static async Task<string?> WeekendTextAsync()
        {
            var now = DateTime.Now;
            if (!(now.DayOfWeek == DayOfWeek.Friday && now.Hour >= 12) && now.DayOfWeek != DayOfWeek.Saturday) return null;
            var friday = now.Date.AddDays(now.DayOfWeek == DayOfWeek.Saturday ? -1 : 0);
            var key = friday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (Preferences.Get(KeyWeekend, "") == key) return null;
            var list = Near(await GetAsync(), 2, 30).Where(x => x.Z.Day >= now.Date && x.Z.Day <= friday.AddDays(1)).ToList();
            if (list.Count == 0) return null;
            Preferences.Set(KeyWeekend, key);
            return string.Join("\n", list.Take(8).Select(x => Line(x.Z, x.Km)));
        }
    }
}
