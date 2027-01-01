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
