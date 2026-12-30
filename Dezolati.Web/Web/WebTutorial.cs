using Dezolati.Services;
using Dezolati.Web.Components;
using Microsoft.AspNetCore.Components;

namespace Dezolati.Web
{
    /// <summary>„Ukázat, jak to funguje“: lístky tutoriálu za sebou (Další / Přeskočit), jako v appce.</summary>
    public static class WebTutorial
    {
        public static async Task ShowAsync(TutorialStep[] steps)
        {
            for (var i = 0; i < steps.Length; i++)
            {
                var kind = steps[i].Preview;
                RenderFragment preview = b =>
                {
                    b.OpenComponent<TutorialPreview>(0);
                    b.AddAttribute(1, nameof(TutorialPreview.Kind), kind);
                    b.CloseComponent();
                };
                var last = i == steps.Length - 1;
                var r = await Note.ShowCustomAsync($"{steps[i].Title}  ({i + 1}/{steps.Length})", steps[i].Text, preview, true,
                    last ? new[] { ("Jasně", PencilVariant.Primary) }
                         : new[] { ("Další", PencilVariant.Primary), ("Přeskočit", PencilVariant.Secondary) });
                if (r != "Další") return;
            }
        }
    }
}
