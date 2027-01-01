using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Widget;
using Dezolati.Services;
using Microsoft.Maui.Graphics.Platform;
using APaint = Android.Graphics.Paint;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;

namespace Dezolati.Droid
{
    /// <summary>
    /// Widget „Lístek“ na plochu: dnešní čárky (kresba jako na lístku, Services/Carky.cs) a tlačítka +1 🍺 🍷 🥃 🍹.
    /// Zápis jde na pozadí přes frontu (i bez signálu, místo jako u zápisu z připomínky); pár vteřin jde „Zpět“.
    /// Data jen z telefonu (LocalCache + fronta) → 0 čtení. Překresluje se po každé změně lístku (WidgetHook).
    /// </summary>
    [BroadcastReceiver(Label = "Dezoláti – lístek", Exported = true)]
    [IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
    [MetaData("android.appwidget.provider", Resource = "@xml/listek_widget")]
    public class ListekWidget : AppWidgetProvider
    {
        internal const string ActionAdd = "cz.elpietro.dezolati.WIDGET_ADD";
        private const string ActionUndo = "cz.elpietro.dezolati.WIDGET_UNDO";
        private const string KeyStatus = "widget_status";       // text „Zapsáno 🍺“
        private const string KeyStatusAt = "widget_status_at";  // kdy (ticks UTC)
        private const string KeyUndo = "widget_undo";           // druh k vrácení
        private static readonly TimeSpan StatusFor = TimeSpan.FromSeconds(6);

        private static readonly (string Kind, string Label, string Emoji)[] Kinds =
        {
            ("pivo", "Pívo", "🍺"), ("vino", "Víno", "🍷"), ("panak", "Panáky", "🥃"), ("michacka", "Míchačky", "🍹")
        };

        public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
        {
            if (context != null) UpdateAll(context);
        }

        public override void OnAppWidgetOptionsChanged(Context? context, AppWidgetManager? appWidgetManager, int appWidgetId, Bundle? newOptions)
        {
            if (context != null) UpdateAll(context);   // změna velikosti → překreslit na novou šířku
        }

        public override void OnReceive(Context? context, Intent? intent)
        {
            base.OnReceive(context, intent);
            if (context == null || intent == null) return;
            var app = context.ApplicationContext ?? context;
            if (intent.Action == ActionAdd)
            {
                var kind = intent.GetStringExtra("kind") ?? "pivo";
                var pending = GoAsync();
                _ = Task.Run(async () =>
                {
                    try { await AddAsync(app, kind); }
                    finally { pending?.Finish(); }
                });
            }
            else if (intent.Action == ActionUndo)
            {
                var pending = GoAsync();
                _ = Task.Run(async () =>
                {
                    try { await UndoAsync(app); }
                    finally { pending?.Finish(); }
                });
            }
        }

        // ---------------- zápis ----------------

        private static (int P, int V, int S, int M) Amounts(string kind) =>
            (kind == "pivo" ? 1 : 0, kind == "vino" ? 1 : 0, kind == "panak" ? 1 : 0, kind == "michacka" ? 1 : 0);

        /// <summary>
        /// Zápis z widgetu. Volá ho neviditelná <see cref="WidgetZapisActivity"/> (je v popředí → smí zjistit polohu,
        /// takže kámoši vidí, kde sedíš); z čistého broadcastu by Android polohu na pozadí nedal.
        /// </summary>
        internal static async Task AddAsync(Context ctx, string kind, bool locate = false)
        {
            // nepřihlášený / držím Suchý únor → otevřít appku (tam se zeptá, jestli fakt vypadnout)
            if (AuthSession.Uid is not string uid || SuchyUnor.WouldDropOut)
            {
                OpenApp(ctx);
                return;
            }
            var (p, v, s, m) = Amounts(kind);
            var emoji = Kinds.First(k => k.Kind == kind).Emoji;
            try
            {
                // s polohou jako ruční zápis (hospoda / doma / venku); bez ní místo z předchozího zápisu
                await new FirestoreService().RecordDrink(uid, null, p, v, s, fromReminder: !locate, michacky: m);
                UserSession.RaiseDrinksChanged();   // otevřený lístek v appce se překreslí
                SetStatus($"Zapsáno {emoji}", kind);
            }
            catch (Exception ex)
            {
                SetStatus($"Nepovedlo se: {ex.Message}", null);
            }
            UpdateAll(ctx);
            HideStatusLater(ctx);
        }

        private static async Task UndoAsync(Context ctx)
        {
            var kind = Preferences.Get(KeyUndo, "");
            if (kind.Length == 0 || AuthSession.Uid is not string uid || !StatusVisible) return;
            var (p, v, s, m) = Amounts(kind);
            try
            {
                await new FirestoreService().RecordCorrection(uid, UserSession.CurrentPubDay, p, v, s, m);
                UserSession.RaiseDrinksChanged();
                SetStatus("Vráceno ↩", null);
            }
            catch (Exception ex)
            {
                SetStatus($"Nepovedlo se: {ex.Message}", null);
            }
            UpdateAll(ctx);
            HideStatusLater(ctx);
        }

        private static void SetStatus(string text, string? undoKind)
        {
            Preferences.Set(KeyStatus, text);
            Preferences.Set(KeyStatusAt, DateTime.UtcNow.Ticks);
            Preferences.Set(KeyUndo, undoKind ?? "");
        }

        private static bool StatusVisible =>
            DateTime.UtcNow - new DateTime(Preferences.Get(KeyStatusAt, 0L), DateTimeKind.Utc) < StatusFor;

        private static void HideStatusLater(Context ctx) =>
            new Handler(Looper.MainLooper!).PostDelayed(() => UpdateAll(ctx), (long)StatusFor.TotalMilliseconds + 300);

        private static void OpenApp(Context ctx)
        {
            var launch = ctx.PackageManager?.GetLaunchIntentForPackage(ctx.PackageName ?? "");
            if (launch == null) return;
            launch.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
            ctx.StartActivity(launch);
        }

        // ---------------- překreslení ----------------

        /// <summary>Překreslí všechny widgety (volá WidgetHook po každé změně lístku v telefonu).</summary>
        public static void UpdateAll(Context ctx)
        {
            try
            {
                var mgr = AppWidgetManager.GetInstance(ctx);
                var ids = mgr?.GetAppWidgetIds(new ComponentName(ctx, Java.Lang.Class.FromType(typeof(ListekWidget))));
                if (mgr == null || ids == null || ids.Length == 0) return;
                var counts = Today();
                foreach (var id in ids) mgr.UpdateAppWidget(id, Build(ctx, mgr, id, counts));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Widget: {ex.Message}");
            }
        }

        /// <summary>Dnešní lístek z telefonu: poslední známý stav + co čeká ve frontě.</summary>
        internal static (DateTime Day, int[] Counts) Today()
        {
            var day = UserSession.CurrentPubDay;
            if (AuthSession.Uid is not string uid) return (day, new int[4]);
            var d = LocalCache.LoadDaily(uid, day);
            var q = DrinkQueue.PendingFor(uid, day);
            return (day, new[]
            {
                Math.Max(0, (d?.Pivo ?? 0) + q.Pivo), Math.Max(0, (d?.Vino ?? 0) + q.Vino),
                Math.Max(0, (d?.Panaky ?? 0) + q.Panaky), Math.Max(0, (d?.Michacky ?? 0) + q.Michacky)
            });
        }

        private static RemoteViews Build(Context ctx, AppWidgetManager mgr, int id, (DateTime Day, int[] Counts) today)
        {
            var views = new RemoteViews(ctx.PackageName, Resource.Layout.listek_widget);

            // šířka widgetu v dp (podle velikosti na ploše)
            var opts = mgr.GetAppWidgetOptions(id);
            var wDp = Math.Max(140, opts?.GetInt(AppWidgetManager.OptionAppwidgetMaxWidth, 0) is int w and > 0 ? w : 250) - 12;
            views.SetImageViewBitmap(Resource.Id.widget_listek, Render(ctx, wDp, today.Day, today.Counts));

            var showStatus = StatusVisible;
            views.SetViewVisibility(Resource.Id.widget_status, showStatus ? Android.Views.ViewStates.Visible : Android.Views.ViewStates.Gone);
            if (showStatus)
            {
                views.SetTextViewText(Resource.Id.widget_status_text, Preferences.Get(KeyStatus, ""));
                var canUndo = Preferences.Get(KeyUndo, "").Length > 0;
                views.SetViewVisibility(Resource.Id.widget_zpet, canUndo ? Android.Views.ViewStates.Visible : Android.Views.ViewStates.Gone);
                views.SetOnClickPendingIntent(Resource.Id.widget_zpet, Broadcast(ctx, ActionUndo, null, 10));
            }

            views.SetOnClickPendingIntent(Resource.Id.widget_pivo, AddIntent(ctx, "pivo", 1));
            views.SetOnClickPendingIntent(Resource.Id.widget_vino, AddIntent(ctx, "vino", 2));
            views.SetOnClickPendingIntent(Resource.Id.widget_panak, AddIntent(ctx, "panak", 3));
            views.SetOnClickPendingIntent(Resource.Id.widget_michacka, AddIntent(ctx, "michacka", 4));

            // ťuk na lístek = otevřít appku
            var launch = ctx.PackageManager?.GetLaunchIntentForPackage(ctx.PackageName ?? "");
            if (launch != null)
            {
                launch.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
                views.SetOnClickPendingIntent(Resource.Id.widget_listek,
                    PendingIntent.GetActivity(ctx, 0, launch, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent));
            }
            return views;
        }

        /// <summary>+1 z widgetu: přes neviditelnou aktivitu (poloha), ne broadcast.</summary>
        internal static PendingIntent? AddIntent(Context ctx, string kind, int request)
        {
            var i = new Intent(ctx, typeof(WidgetZapisActivity));
            i.PutExtra("kind", kind);
            i.AddFlags(ActivityFlags.NewTask | ActivityFlags.NoAnimation | ActivityFlags.ExcludeFromRecents);
            return PendingIntent.GetActivity(ctx, 100 + request, i, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        }

        internal static PendingIntent? Broadcast(Context ctx, string action, string? kind, int request)
        {
            var i = new Intent(ctx, typeof(ListekWidget));
            i.SetAction(action);
            if (kind != null) i.PutExtra("kind", kind);
            return PendingIntent.GetBroadcast(ctx, request, i, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        }

        // ---------------- kresba lístku ----------------

        private static Typeface? _caveat, _caveatBold;

        internal static Typeface Font(Context ctx, bool bold)
        {
            try
            {
                if (bold) return _caveatBold ??= Typeface.CreateFromAsset(ctx.Assets, "Caveat-Bold.ttf")!;
                return _caveat ??= Typeface.CreateFromAsset(ctx.Assets, "Caveat-Regular.ttf")!;
            }
            catch { return Typeface.Default!; }
        }

        /// <summary>Obrázek lístku: „Dnes“ + řádky s čárkami (jen pití, které dnes bylo).</summary>
        private static ABitmap Render(Context ctx, int widthDp, DateTime day, int[] counts)
        {
            var density = ctx.Resources?.DisplayMetrics?.Density ?? 2f;
            const float LabelW = 78, HeaderH = 30, Gap = 4;
            var tallyW = Math.Max(60, widthDp - LabelW);
            var rows = Enumerable.Range(0, 4).Where(i => counts[i] > 0).ToList();
            var rowH = rows.ToDictionary(i => i, i => (float)Math.Max(32, TallyScene.HeightFor(counts[i], tallyW)));
            var heightDp = HeaderH + (rows.Count == 0 ? 30 : rows.Sum(i => rowH[i] + Gap));

            var bmp = ABitmap.CreateBitmap((int)(widthDp * density), (int)(heightDp * density), ABitmap.Config.Argb8888!)!;
            using var canvas = new ACanvas(bmp);
            canvas.Scale(density, density);

            using var ink = new APaint(PaintFlags.AntiAlias) { Color = Android.Graphics.Color.ParseColor("#1E1E2A") };
            ink.SetTypeface(Font(ctx, true));
            ink.TextSize = 22;
            canvas.DrawText("Dnes", 2, 22, ink);
            var total = counts.Sum();
            using var soft = new APaint(PaintFlags.AntiAlias) { Color = Android.Graphics.Color.ParseColor("#6B6B6B") };
            soft.SetTypeface(Font(ctx, false));
            soft.TextSize = 16;
            soft.TextAlign = APaint.Align.Right;
            canvas.DrawText(total == 0 ? "" : Cz.Plural(total, "kousek", "kousky", "kousků"), widthDp - 4, 22, soft);

            var y = HeaderH;
            if (rows.Count == 0)
            {
                soft.TextAlign = APaint.Align.Left;
                soft.TextSize = 18;
                canvas.DrawText("Zatím čistý lístek 👌", 2, y + 20, soft);
                return bmp;
            }

            ink.SetTypeface(Font(ctx, false));
            ink.TextSize = 20;
            var pc = new PlatformCanvas(ctx) { Canvas = canvas };
            foreach (var i in rows)
            {
                canvas.DrawText(Kinds[i].Label, 2, y + 22, ink);
                canvas.Save();
                canvas.Translate(LabelW, y);
                foreach (var node in TallyScene.Build(counts[i], tallyW, day, i)) Controls.SceneDrawable.Render(pc, node);
                canvas.Restore();
                y += rowH[i] + Gap;
            }
            return bmp;
        }
    }
}
