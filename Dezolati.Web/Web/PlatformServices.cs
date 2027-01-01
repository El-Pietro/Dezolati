using System.Text.Json;
using Dezolati.Models;

namespace Dezolati.Services
{
    /// <summary>
    /// Webová verze PushService (Services/PushService.cs v appce): nastavení hlášení kámošům a „kde sedím“.
    /// Oznámení (fáze 2) a poloha / hospoda podle GPS (fáze 3) zatím na webu nejsou → zápis jde bez místa.
    /// Klíče v úložišti jsou stejné jako v appce.
    /// </summary>
    public static class PushService
    {
        private const string KeySharePub = "share_pub";
        private const string KeyDetectPub = "detect_pub";
        private const string KeyShareLevel = "share_level";

        public static int ShareLevel
        {
            get => Preferences.ContainsKey(KeyShareLevel)
                ? Math.Clamp(Preferences.Get(KeyShareLevel, 1), 0, 2)
                : 2;
            set
            {
                Preferences.Set(KeyShareLevel, Math.Clamp(value, 0, 2));
                Preferences.Set(KeySharePub, value == 2);
            }
        }

        public static bool SharePub => ShareLevel == 2;
        public static bool ShareDrink => ShareLevel >= 1;

        public static bool DetectPub
        {
            get => Preferences.Get(KeyDetectPub, true);
            set => Preferences.Set(KeyDetectPub, value);
        }

        private record LastPubInfo(DateTime Day, string? PubId, string? PubName, string? Place = null, double? Lat = null, double? Lon = null);

        private static string LastPubKey(string uid) => $"last_pub_{uid}";

        public static void RememberPlace(string uid, DateTime day, PlaceInfo place)
        {
            try
            {
                Preferences.Set(LastPubKey(uid), JsonSerializer.Serialize(
                    new LastPubInfo(day.Date, place.PubId, place.PubName, place.Place, place.Lat, place.Lon)));
            }
            catch { }
        }

        private static LastPubInfo? LastInfo(string uid, DateTime day)
        {
            try
            {
                var json = Preferences.Get(LastPubKey(uid), null as string);
                if (string.IsNullOrEmpty(json)) return null;
                var info = JsonSerializer.Deserialize<LastPubInfo>(json);
                return info != null && info.Day.Date == day.Date ? info : null;
            }
            catch
            {
                return null;
            }
        }

        public static string? LastPubName(string uid, DateTime day)
        {
            if (!DetectPub) return null;
            var info = LastInfo(uid, day);
            return info?.Place == Place.Home ? "doma" : info?.PubName;
        }

        public static PlaceInfo LastPlace(string uid, DateTime day)
        {
            var info = LastInfo(uid, day);
            return info == null ? PlaceInfo.Unknown : new PlaceInfo(info.Place, info.PubId, info.PubName, info.Lat, info.Lon);
        }

        // ---------------- web push (token prohlížeče do PushTokens, posílá server) ----------------

        private const string KeyToken = "push_token";
        private const string KeyTokenUid = "push_token_uid";

        /// <summary>Na webu se token získává ve Web/WebPush.cs (potřebuje prohlížeč) – tady nic.</summary>
        public static Task InitAsync() => Task.CompletedTask;

        private static string DocId(string token) =>
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

        /// <summary>Token prohlížeče → PushTokens/{sha256} (stejně jako telefon). Uloží se jen při změně.</summary>
        public static async Task SaveTokenAsync(string uid, string? token)
        {
            if (string.IsNullOrEmpty(token)) return;
            if (Preferences.Get(KeyToken, "") == token && Preferences.Get(KeyTokenUid, "") == uid) return;

            await FirestoreRest.PatchAsync($"PushTokens/{DocId(token)}", new()
            {
                ["Uid"] = uid,
                ["Token"] = token,
                ["Platform"] = "Web",
                ["UpdatedAt"] = DateTime.UtcNow
            });
            Preferences.Set(KeyToken, token);
            Preferences.Set(KeyTokenUid, uid);
        }

        public static bool HasToken => Preferences.Get(KeyToken, "").Length > 0;

        /// <summary>Při odhlášení / vypnutí: tenhle prohlížeč už nemá dostávat oznámení.</summary>
        public static async Task UnregisterAsync()
        {
            var token = Preferences.Get(KeyToken, "");
            if (token.Length == 0) return;
            try { await FirestoreRest.DeleteAsync($"PushTokens/{DocId(token)}"); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Push unregister: {ex.Message}"); }
            Preferences.Remove(KeyToken);
            Preferences.Remove(KeyTokenUid);
        }

        private const double PubRadiusMeters = 60;

        /// <summary>
        /// Kde teď jsem (stejně jako v appce): doma do 80 m, hospoda do 60 m, jinde, nebo nevím.
        /// Poloha z prohlížeče (poprvé se zeptá), max. pár sekund – zápis nesmí čekat.
        /// </summary>
        /// <summary>Přesná poloha teď (hlášení trhů), max. 10 s. Null = nejde (WebGeo.LastError říká proč).</summary>
        public static async Task<(double Lat, double Lon, double? Accuracy)?> LocateAsync()
        {
            var loc = await Dezolati.Web.WebGeo.GetAsync(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30));
            if (loc is not { } l) return null;
            LastLocation.Remember(l.Lat, l.Lon, l.Accuracy);
            return (l.Lat, l.Lon, l.Accuracy);
        }

        public static async Task<PlaceInfo> PlaceHereAsync()
        {
            if (!DetectPub && !SharePub) return PlaceInfo.Unknown;
            try
            {
                var loc = await Dezolati.Web.WebGeo.GetAsync(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(10));
                if (loc is not { } l) return PlaceInfo.Unknown;

                LastLocation.Remember(l.Lat, l.Lon, l.Accuracy);
                // poloha „lítá“ (v hospodě, slabé GPS) → podle ní nic nepoznávat; zápis vezme místo z předchozího
                if (l.Accuracy is double acc && acc > LastLocation.MaxPlaceAccuracy) return PlaceInfo.Unknown;
                // domov má přednost před hospodou vedle (ruční oprava na lístku to přebije)
                var homeDist = HomePlace.Location is { } home ? PubCatalog.DistanceMeters(l.Lat, l.Lon, home.Lat, home.Lon) : double.MaxValue;
                var nearHome = homeDist <= HomePlace.RadiusMeters;

                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    await PubCatalog.EnsureCellsAsync(PubCatalog.CellsNear(l.Lat, l.Lon), cts.Token);
                }
                catch { }
                await PubService.LoadOverlayAsync();
                var pub = PubService.Nearest(l.Lat, l.Lon, PubRadiusMeters);
                // do 80 m od domova je doma, i když je hospoda blíž (poloha doma skáče; opravit jde ťuknutím na lístek)
                if (nearHome)
                    return new PlaceInfo(Place.Home, null, null, l.Lat, l.Lon);
                return pub == null
                    ? new PlaceInfo(Place.Other, null, null, l.Lat, l.Lon)
                    : new PlaceInfo(Place.Pub, pub.Id, PubService.NameOf(pub), pub.Lat, pub.Lon);
            }
            catch
            {
                return PlaceInfo.Unknown;
            }
        }
    }

    /// <summary>
    /// Připomínky „už X minut nic?“ na webu: prohlížeč si oznámení naplánovat neumí → minuty jdou se zápisem
    /// (Drinks.Remind) a server pošle web push (functions webReminder). Další zápis připomínku posune.
    /// „Dneska končím“ = do konce tahu se nic neplánuje; ruční zápis to zase zapne.
    /// </summary>
    public static class Reminders
    {
        private const string KeyEnabled = "rem_enabled";
        private const string KeyMinutes = "rem_minutes";
        private const string KeyStopDay = "rem_stop_day";

        public static int Minutes
        {
            get => Preferences.Get(KeyEnabled, true) ? Preferences.Get(KeyMinutes, 30) : 0;
            set
            {
                Preferences.Set(KeyEnabled, value > 0);
                if (value > 0) Preferences.Set(KeyMinutes, value);
            }
        }

        /// <summary>Minuty do zápisu pro server; 0 = nic neplánovat (vypnuto, končím, bez oznámení v prohlížeči).</summary>
        public static int ServerMinutes(DateTime day, bool fromReminder)
        {
            if (!fromReminder) Preferences.Remove(KeyStopDay);   // ruční zápis = zjevně nekončíš
            if (Preferences.Get(KeyStopDay, "") == PubDay.Key(day)) return 0;
            return PushService.HasToken ? Minutes : 0;
        }

        /// <summary>Tlačítko „Dneska končím“ v připomínce.</summary>
        public static void StopToday() => Preferences.Set(KeyStopDay, PubDay.Key(UserSession.CurrentPubDay));

        public static Task OnDrinkRecordedAsync(DateTime day, int pivo, int vino, int panaky, bool fromReminder) => Task.CompletedTask;
        public static void OnCorrection(DateTime day, int pivo, int vino, int panaky) { }
        public static void Adjust(DateTime day, int pivo, int vino, int panaky) { }
        public static void Cancel() { }
    }
}
