using Dezolati.Services;

namespace Dezolati.Controls;

/// <summary>Mini detail zábavy (seznam, Akce, mapa): co, kdo hraje, kdy, kde + Na mapě / Uložit na mapu / Web kapely.</summary>
public static class ZabavaDetail
{
    public static async Task ShowAsync(Page page, Zabava z, double? km, bool fromMap = false)
    {
        const string map = "Na mapě", web = "Web kapely", close = "Zavřít";
        var save = Zabavy.IsSaved(z) ? "Odebrat z mapy" : "Uložit na mapu";
        var buttons = new List<(string, PencilVariant)>();
        if (!fromMap && z.Lat != null) buttons.Add((map, PencilVariant.Primary));
        if (z.Lat != null) buttons.Add((save, fromMap ? PencilVariant.Primary : PencilVariant.Secondary));
        if (z.Url != null) buttons.Add((web, PencilVariant.Secondary));
        buttons.Add((close, PencilVariant.Secondary));
        var r = await Listek.ShowAsync(page, $"{z.What} – {z.Where}", Zabavy.Detail(z, km), buttons.ToArray());
        if (r == map)
            await Shell.Current.GoToAsync("//Hospody", new Dictionary<string, object> { ["zabava"] = z.Key });
        else if (r == save)
        {
            var on = Zabavy.ToggleSaved(z);
            await Listek.AlertAsync(page, "Zábavy", on ? "Uloženo – na mapě hospod je jako fialová tečka, dokud akce neproběhne." : "Odebráno z mapy.");
        }
        else if (r == web && z.Url != null)
            await Launcher.OpenAsync(z.Url);
    }
}
