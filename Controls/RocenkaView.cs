using Dezolati.Services;

namespace Dezolati.Controls;

/// <summary>Roční souhrn (Services/Rocenka.cs) na lístku: karty za sebou, poslední se Sdílet.</summary>
public static class RocenkaView
{
    /// <summary>Po spuštění jednou v lednu.</summary>
    public static async Task AutoShowAsync(Page page)
    {
        if (Rocenka.OfferedYear is not int year || !Rocenka.ShouldAutoShow(year) || AuthSession.Uid is not string uid) return;
        try
        {
            var cards = await Rocenka.BuildAsync(uid, year);
            Rocenka.MarkSeen(year);   // i když nic nepil – jen jednou
            if (cards == null) return;
            var go = await Listek.ShowAsync(page, $"Tvůj rok {year} 🍻", "Spočítal jsem, co všechno jsi za rok vypil(a). Chceš to vidět?",
                ("Ukaž", PencilVariant.Primary), ("Radši ne", PencilVariant.Secondary));
            if (go == "Ukaž") await ShowCardsAsync(page, year, cards);
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Ročenka: {ex.Message}"); }
    }

    /// <summary>Z tlačítka ve statistikách.</summary>
    public static async Task ShowAsync(Page page, int year)
    {
        if (AuthSession.Uid is not string uid) return;
        List<RocenkaCard>? cards;
        try { cards = await Rocenka.BuildAsync(uid, year); }
        catch (Exception ex)
        {
            await Listek.AlertAsync(page, "Ročenka", Net.IsNetworkError(ex) ? "Bez signálu to nespočítám." : ex.Message);
            return;
        }
        Rocenka.MarkSeen(year);
        if (cards == null)
        {
            await Listek.AlertAsync(page, $"Rok {year}", "Za celý rok ani čárka. Buď abstinent, nebo lhář.");
            return;
        }
        await ShowCardsAsync(page, year, cards);
    }

    private static async Task ShowCardsAsync(Page page, int year, List<RocenkaCard> cards)
    {
        var steps = cards.Take(cards.Count - 1)
            .Select((c, i) => ($"{c.Title}  ({i + 1}/{cards.Count})", (string?)c.Text, (View?)null)).ToList();
        await Listek.ShowStepsAsync(page, steps);
        var last = cards[^1];
        var r = await Listek.ShowAsync(page, last.Title, last.Text, ("Sdílet", PencilVariant.Primary), ("Zavřít", PencilVariant.Secondary));
        if (r != "Sdílet") return;
#if ANDROID
        try
        {
            // obrázek lístku (slíbený) – text jde jako popisek pro appky, které obrázek neberou
            var path = Dezolati.Droid.ShareImage.Render(Rocenka.ImageLines(year, cards), $"dezolati-rok-{year}.png");
            await Share.Default.RequestAsync(new ShareFileRequest { Title = $"Můj rok {year}", File = new ShareFile(path, "image/png") });
            return;
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Ročenka obrázek: {ex.Message}"); }
#endif
        await Share.Default.RequestAsync(new ShareTextRequest { Title = $"Můj rok {year}", Text = Rocenka.ShareText(year, cards) });
    }
}
