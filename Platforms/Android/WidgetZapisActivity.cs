using Android.App;
using Android.Content;
using Android.OS;

namespace Dezolati.Droid
{
    /// <summary>
    /// Neviditelná aktivita pro +1 z widgetu: je na chvíli v popředí, takže smí zjistit polohu
    /// (hospoda / doma / venku → kámoši vidí, kde sedíš). Zapíše a hned se zavře, appka se neotevře.
    /// </summary>
    [Activity(Theme = "@android:style/Theme.Translucent.NoTitleBar", NoHistory = true, ExcludeFromRecents = true,
              TaskAffinity = "cz.elpietro.dezolati.widget", Exported = false, LaunchMode = Android.Content.PM.LaunchMode.SingleInstance)]
    public class WidgetZapisActivity : Activity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            OverridePendingTransition(0, 0);
            // zjišťování polohy trvá pár vteřin – okno je průhledné a ťuknutí propouští na plochu
            Window?.AddFlags(Android.Views.WindowManagerFlags.NotTouchable | Android.Views.WindowManagerFlags.NotFocusable);
            var kind = Intent?.GetStringExtra("kind") ?? "pivo";
            var app = ApplicationContext ?? this;
            _ = Task.Run(async () =>
            {
                try { await ListekWidget.AddAsync(app, kind, locate: true); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Widget zápis: {ex.Message}"); }
                finally
                {
                    RunOnUiThread(() =>
                    {
                        Finish();
                        OverridePendingTransition(0, 0);
                    });
                }
            });
        }
    }
}
