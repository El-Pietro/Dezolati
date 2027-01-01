using Dezolati.Services;
using Microsoft.JSInterop;

namespace Dezolati.Web
{
    /// <summary>Roční souhrn (Services/Rocenka.cs) na webu: lístky za sebou, poslední se Sdílet.</summary>
    public static class WebRocenka
    {
        public static async Task AutoShowAsync()
        {
            if (Rocenka.OfferedYear is not int year || !Rocenka.ShouldAutoShow(year) || AuthSession.Uid is not string uid) return;
            try
            {
                var cards = await Rocenka.BuildAsync(uid, year);
                Rocenka.MarkSeen(year);
                if (cards == null) return;
                var go = await Note.ShowAsync($"Tvůj rok {year} 🍻", "Spočítal jsem, co všechno jsi za rok vypil(a). Chceš to vidět?",
                    ("Ukaž", PencilVariant.Primary), ("Radši ne", PencilVariant.Secondary));
                if (go == "Ukaž") await ShowCardsAsync(year, cards);
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Ročenka: {ex.Message}"); }
        }

        public static async Task ShowAsync(int year)
        {
            if (AuthSession.Uid is not string uid) return;
            List<RocenkaCard>? cards;
            try
            {
                using (Note.Busy($"Rok {year}", "Počítám…")) cards = await Rocenka.BuildAsync(uid, year);
            }
            catch (Exception ex)
            {
                await Note.AlertAsync("Ročenka", Net.IsNetworkError(ex) ? "Bez signálu to nespočítám." : ex.Message);
                return;
            }
            Rocenka.MarkSeen(year);
            if (cards == null)
            {
                await Note.AlertAsync($"Rok {year}", "Za celý rok ani čárka. Buď abstinent, nebo lhář.");
                return;
            }
            await ShowCardsAsync(year, cards);
        }

        private static async Task ShowCardsAsync(int year, List<RocenkaCard> cards)
        {
            for (var i = 0; i < cards.Count - 1; i++)
            {
                var r = await Note.ShowAsync($"{cards[i].Title}  ({i + 1}/{cards.Count})", cards[i].Text,
                    ("Další", PencilVariant.Primary), ("Přeskočit", PencilVariant.Secondary));
                if (r != "Další") break;
            }
            var last = cards[^1];
            var s = await Note.ShowAsync(last.Title, last.Text, ("Sdílet", PencilVariant.Primary), ("Zavřít", PencilVariant.Secondary));
            if (s != "Sdílet" || WebPlatform.Js is not { } js) return;
            // obrázek lístku (canvas v prohlížeči); kde sdílení souborů neumí, stáhne se
            var lines = Rocenka.ImageLines(year, cards).Select(l => new object[] { l.Text, l.Style }).ToArray();
            var res = await js.InvokeAsync<string>("dz.shareImage", lines, $"dezolati-rok-{year}.png", $"Můj rok {year}");
            if (res == "downloaded") await Note.AlertAsync("Staženo", "Obrázek je ve stažených souborech, pošli ho, kam chceš.");
            else if (res == "")
            {
                var t = await js.InvokeAsync<string>("dz.share", $"Můj rok {year}", Rocenka.ShareText(year, cards), "");
                if (t == "copied") await Note.AlertAsync("Zkopírováno", "Souhrn je ve schránce, pošli ho, kam chceš.");
            }
        }
    }
}
