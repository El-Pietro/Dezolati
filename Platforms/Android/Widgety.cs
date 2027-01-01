using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Text;
using Android.Widget;
using Dezolati.Services;
using APaint = Android.Graphics.Paint;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;

namespace Dezolati.Droid
{
    /// <summary>
    /// Další widgety na plochu (vedle <see cref="ListekWidget"/>): mini pivo, tlačítka, promile, Suchý únor, kdo pije.
    /// Všechno z telefonu (lístek + fronta, odhad promile, oznámení od kámošů) → 0 čtení.
    /// Zápis +1 jde přes ListekWidget (stejná fronta, stejné „Zapsáno · Zpět“ na velkém widgetu).
    /// </summary>
    public static class Widgety
    {
        /// <summary>Překreslí všechny druhy widgetů (volá WidgetHook po každé změně).</summary>
        public static void UpdateAll(Context ctx)
        {
            ListekWidget.UpdateAll(ctx);
            Update<MiniWidget>(ctx, MiniWidget.Build);
            Update<TlacitkaWidget>(ctx, TlacitkaWidget.Build);
            Update<PromileWidget>(ctx, PromileWidget.Build);
            Update<SuchyWidget>(ctx, SuchyWidget.Build);
            Update<PijouWidget>(ctx, PijouWidget.Build);
        }

        internal static void Update<T>(Context ctx, Func<Context, AppWidgetManager, int, RemoteViews> build) where T : AppWidgetProvider
        {
            try
            {
                var mgr = AppWidgetManager.GetInstance(ctx);
                var ids = mgr?.GetAppWidgetIds(new ComponentName(ctx, Java.Lang.Class.FromType(typeof(T))));
                if (mgr == null || ids == null) return;
                foreach (var id in ids) mgr.UpdateAppWidget(id, build(ctx, mgr, id));
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Widget {typeof(T).Name}: {ex.Message}"); }
        }

        internal static PendingIntent? OpenApp(Context ctx)
        {
            var launch = ctx.PackageManager?.GetLaunchIntentForPackage(ctx.PackageName ?? "");
            if (launch == null) return null;
            launch.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
            return PendingIntent.GetActivity(ctx, 0, launch, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        }

        internal static int WidthDp(AppWidgetManager mgr, int id, int fallback) =>
            Math.Max(80, mgr.GetAppWidgetOptions(id)?.GetInt(AppWidgetManager.OptionAppwidgetMaxWidth, 0) is int w and > 0 ? w : fallback) - 12;

        /// <summary>Řádky textu (Caveat) do obrázku: (text, velikost, tučně, barva).</summary>
        internal static ABitmap TextArt(Context ctx, int widthDp, IEnumerable<(string Text, float Size, bool Bold, string Color)> lines)
        {
            var density = ctx.Resources?.DisplayMetrics?.Density ?? 2f;
            var w = (int)(widthDp * density);
#pragma warning disable CS0618, CA1422
            var layouts = lines.Select(l =>
            {
                var p = new TextPaint(PaintFlags.AntiAlias) { TextSize = l.Size * density, Color = global::Android.Graphics.Color.ParseColor(l.Color) };
                p.SetTypeface(ListekWidget.Font(ctx, l.Bold));
                return new StaticLayout(l.Text.Length == 0 ? " " : l.Text, p, w, global::Android.Text.Layout.Alignment.AlignNormal!, 1f, 0f, false);
            }).ToList();
#pragma warning restore CS0618, CA1422
            var h = Math.Max(1, layouts.Sum(l => l.Height));
            var bmp = ABitmap.CreateBitmap(w, h, ABitmap.Config.Argb8888!)!;
            using var c = new ACanvas(bmp);
            float y = 0;
            foreach (var l in layouts) { c.Save(); c.Translate(0, y); l.Draw(c); c.Restore(); y += l.Height; }
            return bmp;
        }

        internal const string Ink = "#1E1E2A", Soft = "#6B6B6B", Pencil = "#6B3E1E", Blue = "#16237E";
    }

    public abstract class DzWidgetBase : AppWidgetProvider
    {
        public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
        {
            if (context != null) Widgety.UpdateAll(context);
        }

        public override void OnAppWidgetOptionsChanged(Context? context, AppWidgetManager? appWidgetManager, int appWidgetId, Bundle? newOptions)
        {
            if (context != null) Widgety.UpdateAll(context);
        }
    }

    /// <summary>1×1: 🍺 +1 a kolik dnes piv.</summary>
    [BroadcastReceiver(Label = "Dezoláti – pivo +1", Exported = true)]
    [IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
    [MetaData("android.appwidget.provider", Resource = "@xml/mini_widget")]
    public class MiniWidget : DzWidgetBase
    {
        internal static RemoteViews Build(Context ctx, AppWidgetManager mgr, int id)
        {
            var v = new RemoteViews(ctx.PackageName, Resource.Layout.widget_mini);
            v.SetTextViewText(Resource.Id.mini_pocet, ListekWidget.Today().Counts[0].ToString());
            v.SetOnClickPendingIntent(Resource.Id.widget_root, ListekWidget.AddIntent(ctx, "pivo", 21));
            return v;
        }
    }

    /// <summary>4×1: 🍺 🍷 🥃 🍹 +1, pod emoji dnešní počet.</summary>
    [BroadcastReceiver(Label = "Dezoláti – tlačítka", Exported = true)]
    [IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
    [MetaData("android.appwidget.provider", Resource = "@xml/tlacitka_widget")]
    public class TlacitkaWidget : DzWidgetBase
    {
        internal static RemoteViews Build(Context ctx, AppWidgetManager mgr, int id)
        {
            var v = new RemoteViews(ctx.PackageName, Resource.Layout.widget_tlacitka);
            var c = ListekWidget.Today().Counts;
            var items = new[] { (Resource.Id.tl_pivo, "🍺", "pivo"), (Resource.Id.tl_vino, "🍷", "vino"), (Resource.Id.tl_panak, "🥃", "panak"), (Resource.Id.tl_michacka, "🍹", "michacka") };
            for (var i = 0; i < items.Length; i++)
            {
                var (res, emoji, kind) = items[i];
                v.SetTextViewText(res, c[i] > 0 ? $"{emoji} {c[i]}" : emoji);
                v.SetOnClickPendingIntent(res, ListekWidget.AddIntent(ctx, kind, 31 + i));
            }
            return v;
        }
    }

    /// <summary>2×1: ≈ ‰, kdy střízlivý, poslední zápis.</summary>
    [BroadcastReceiver(Label = "Dezoláti – promile", Exported = true)]
    [IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
    [MetaData("android.appwidget.provider", Resource = "@xml/promile_widget")]
    public class PromileWidget : DzWidgetBase
    {
        internal static RemoteViews Build(Context ctx, AppWidgetManager mgr, int id)
        {
            var v = new RemoteViews(ctx.PackageName, Resource.Layout.widget_obrazek);
            var lines = new List<(string, float, bool, string)>();
            if (AuthSession.Uid is not string uid)
                lines.Add(("Přihlas se v appce", 18, false, Widgety.Soft));
            else
            {
                var cached = LocalCache.LoadProfile(uid);
                var gender = cached?.Profile.Gender;
                if (!Promile.Enabled || Promile.WeightKg < 30)
                    lines.Add(("Promile: vyplň váhu v Nastavení", 17, false, Widgety.Soft));
                else if (Promile.Estimate(uid, gender) is { } e)
                {
                    lines.Add(($"≈ {e.Promile.ToString("0.0", new System.Globalization.CultureInfo("cs-CZ"))} ‰", 30, true, Widgety.Ink));
                    lines.Add((Promile.SoberText(e.SoberAtLocal, gender), 17, false, Widgety.Pencil));
                }
                else
                    lines.Add(("Střízlivý/á 👌", 26, true, Widgety.Ink));
                if (cached?.LastDrinkAt is DateTime last)
                    lines.Add(($"poslední zápis {last.ToLocalTime():d. M. H:mm}", 14, false, Widgety.Soft));
            }
            v.SetImageViewBitmap(Resource.Id.widget_obrazek, Widgety.TextArt(ctx, Widgety.WidthDp(mgr, id, 160), lines));
            v.SetOnClickPendingIntent(Resource.Id.widget_root, Widgety.OpenApp(ctx));
            return v;
        }
    }

    /// <summary>2×1: Suchý únor – kolikátý den držím, kolik drží v appce.</summary>
    [BroadcastReceiver(Label = "Dezoláti – Suchý únor", Exported = true)]
    [IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
    [MetaData("android.appwidget.provider", Resource = "@xml/suchy_widget")]
    public class SuchyWidget : DzWidgetBase
    {
        internal static RemoteViews Build(Context ctx, AppWidgetManager mgr, int id)
        {
            var v = new RemoteViews(ctx.PackageName, Resource.Layout.widget_obrazek);
            var year = DateTime.Now.Month <= 3 ? DateTime.Now.Year : DateTime.Now.Year + 1;
            var s = SuchyUnor.LocalState(year);
            var day = SuchyUnor.DayOfChallenge(year);
            var lines = new List<(string, float, bool, string)> { ($"🏜️ Suchý únor {year}", 17, true, Widgety.Pencil) };
            if (!s.Joined) lines.Add((SuchyUnor.JoinOpen(year) ? "Nejsi přihlášený/á – v Kámoších" : "Letos bez tebe", 17, false, Widgety.Soft));
            else if (s.Out) lines.Add(("💀 Vypadl(a) jsi", 24, true, Widgety.Ink));
            else if (day == 0) lines.Add(($"Start za {(new DateTime(year, 2, 1) - DateTime.Today).Days} dní", 24, true, Widgety.Ink));
            else if (DateTime.Today > new DateTime(year, 2, DateTime.DaysInMonth(year, 2))) lines.Add(("🏆 Vydržel(a) jsi!", 24, true, Widgety.Ink));
            else lines.Add(($"Držíš {day}. den", 26, true, Widgety.Ink));
            if (s.Total > 0) lines.Add(($"v appce drží {s.Holding} z {s.Total}", 14, false, Widgety.Soft));
            v.SetImageViewBitmap(Resource.Id.widget_obrazek, Widgety.TextArt(ctx, Widgety.WidthDp(mgr, id, 160), lines));
            v.SetOnClickPendingIntent(Resource.Id.widget_root, Widgety.OpenApp(ctx));
            return v;
        }
    }

    /// <summary>3×2: kdo z kámošů teď pije (z oznámení „si právě dal…“ za 3 h).</summary>
    [BroadcastReceiver(Label = "Dezoláti – kdo pije", Exported = true)]
    [IntentFilter(new[] { AppWidgetManager.ActionAppwidgetUpdate })]
    [MetaData("android.appwidget.provider", Resource = "@xml/pijou_widget")]
    public class PijouWidget : DzWidgetBase
    {
        internal static RemoteViews Build(Context ctx, AppWidgetManager mgr, int id)
        {
            var v = new RemoteViews(ctx.PackageName, Resource.Layout.widget_obrazek);
            var list = PushAndroid.WidgetDrinkers();
            var lines = new List<(string, float, bool, string)> { ("🍻 Kdo pije", 19, true, Widgety.Pencil) };
            if (list.Count == 0) lines.Add(("Nikdo z kámošů teď nepije. Začni ty.", 16, false, Widgety.Soft));
            foreach (var d in list.Take(5))
                lines.Add(($"{d.Line}  ({d.At.ToLocalTime():H:mm})", 16, false, Widgety.Ink));
            if (list.Count > 5) lines.Add(($"a další {list.Count - 5}", 14, false, Widgety.Soft));
            v.SetImageViewBitmap(Resource.Id.widget_obrazek, Widgety.TextArt(ctx, Widgety.WidthDp(mgr, id, 240), lines));
            v.SetOnClickPendingIntent(Resource.Id.widget_root, Widgety.OpenApp(ctx));
            return v;
        }
    }
}
