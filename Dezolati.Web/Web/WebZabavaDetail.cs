using Dezolati.Services;
using Microsoft.AspNetCore.Components;

namespace Dezolati.Web
{
    /// <summary>Mini detail zábavy (Controls/ZabavaDetail v appce): Na mapě / Uložit na mapu / Web kapely.</summary>
    public static class WebZabavaDetail
    {
        public static async Task ShowAsync(Zabava z, double? km, NavigationManager nav, bool fromMap = false)
        {
            const string map = "Na mapě", web = "Web kapely", close = "Zavřít";
            var save = Zabavy.IsSaved(z) ? "Odebrat z mapy" : "Uložit na mapu";
            var buttons = new List<(string, PencilVariant)>();
            if (!fromMap && z.Lat != null) buttons.Add((map, PencilVariant.Primary));
            if (z.Lat != null) buttons.Add((save, fromMap ? PencilVariant.Primary : PencilVariant.Secondary));
            if (z.Url != null) buttons.Add((web, PencilVariant.Secondary));
            buttons.Add((close, PencilVariant.Secondary));
            var r = await Note.ShowAsync($"{z.What} – {z.Where}", Zabavy.Detail(z, km), buttons.ToArray());
            if (r == map) nav.NavigateTo("hospody?zabava=" + Uri.EscapeDataString(z.Key));
            else if (r == save)
            {
                var on = Zabavy.ToggleSaved(z);
                await Note.AlertAsync("Zábavy", on ? "Uloženo – na mapě hospod je jako fialová tečka, dokud akce neproběhne." : "Odebráno z mapy.");
            }
            else if (r == web && z.Url != null && WebPlatform.Js is { } js)
                await Microsoft.JSInterop.JSRuntimeExtensions.InvokeVoidAsync(js, "open", z.Url, "_blank");   // nová karta, appka zůstane
        }
    }
}
