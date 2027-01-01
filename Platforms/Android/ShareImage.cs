using Android.Graphics;
using Android.Text;
using APaint = Android.Graphics.Paint;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;

namespace Dezolati.Droid
{
    /// <summary>Obrázek ke sdílení (ročenka): papírový lístek s textem v Caveatu, PNG do cache.</summary>
    public static class ShareImage
    {
        private const int W = 1080, Pad = 70;

        /// <summary>Řádky (text, styl: 0 nadpis, 1 nadpis karty, 2 text, 3 patička) → cesta k PNG.</summary>
        public static string Render(IReadOnlyList<(string Text, int Style)> lines, string fileName)
        {
            var ctx = global::Android.App.Application.Context;
            Typeface Face(bool bold)
            {
                try { return Typeface.CreateFromAsset(ctx.Assets, bold ? "Caveat-Bold.ttf" : "Caveat-Regular.ttf")!; }
                catch { return Typeface.Default!; }
            }
            TextPaint MakePaint(int style)
            {
                var p = new TextPaint(PaintFlags.AntiAlias);
                p.SetTypeface(Face(style <= 1));
                p.TextSize = style switch { 0 => 78, 1 => 56, 3 => 34, _ => 44 };
                p.Color = global::Android.Graphics.Color.ParseColor(style switch { 1 => "#6B3E1E", 3 => "#8A8A7A", _ => "#1E1E2A" });
                return p;
            }

#pragma warning disable CS0618, CA1422   // StaticLayout(…) – jde na všech verzích Androidu
            var layouts = lines.Select(l => (Layout: new StaticLayout(l.Text.Length == 0 ? " " : l.Text, MakePaint(l.Style), W - 2 * Pad,
                l.Style is 0 or 3 ? global::Android.Text.Layout.Alignment.AlignCenter! : global::Android.Text.Layout.Alignment.AlignNormal!, 1f, 0f, false),
                Gap: l.Style switch { 0 => 40, 1 => 36, 3 => 40, _ => 10 },
                Top: l.Style == 1 && l != lines.First(x => x.Style == 1) ? 34 : 0)).ToList();   // mezera před další kartou
#pragma warning restore CS0618, CA1422
            var height = Pad + layouts.Sum(x => x.Top + x.Layout.Height + x.Gap) + Pad;

            var bmp = ABitmap.CreateBitmap(W, height, ABitmap.Config.Argb8888!)!;
            using (var c = new ACanvas(bmp))
            {
                c.DrawColor(global::Android.Graphics.Color.ParseColor("#3B2314"));   // dřevo okolo
                using var paper = new APaint(PaintFlags.AntiAlias) { Color = global::Android.Graphics.Color.ParseColor("#F5F5DC") };
                c.DrawRoundRect(new global::Android.Graphics.RectF(24, 24, W - 24, height - 24), 18, 18, paper);
                float y = Pad;
                foreach (var (layout, gap, top) in layouts)
                {
                    y += top;
                    c.Save();
                    c.Translate(Pad, y);
                    layout.Draw(c);
                    c.Restore();
                    y += layout.Height + gap;
                }
            }
            var path = System.IO.Path.Combine(FileSystem.CacheDirectory, fileName);
            using (var fs = File.Create(path)) bmp.Compress(ABitmap.CompressFormat.Png!, 100, fs);
            bmp.Recycle();
            return path;
        }
    }
}
