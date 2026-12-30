using System.Globalization;

namespace Dezolati.Services
{
    /// <summary>Jedna šipka z terče: „T20“ = 60, „D5“ = 10, „Bull“ = 50, „25“, „0“ (mimo).</summary>
    public sealed record DartHit(string Name, int Value);

    /// <summary>
    /// Terč pro šipky (kalkulačka 🧮): kresba tužkou jako SceneNode (appka SceneDrawable, web SVG)
    /// a ťuknutí → pole. Plátno Size × Size, poměry podle skutečného terče (double 170 mm od středu).
    /// </summary>
    public static class DartBoard
    {
        public const double Size = 320;
        private const double C = Size / 2, R = 132;   // R = vnější hrana doublu; okolo čísla
        private static double Mm(double mm) => mm / 170.0 * R;
        private static readonly double RBull = Mm(6.35), ROuterBull = Mm(15.9), RTripleIn = Mm(99), RTripleOut = Mm(107),
            RDoubleIn = Mm(162), RDoubleOut = R;

        /// <summary>Čísla po směru hodin od dvacítky nahoře.</summary>
        public static readonly int[] Order = { 20, 1, 18, 4, 13, 6, 10, 15, 2, 17, 3, 19, 7, 16, 8, 11, 14, 9, 12, 5 };

        private const string Ink = "#1E1E2A";
        private const string LightA = "#F5F0DC", LightB = "#E2D2B0";          // jednoduchá pole (papír / káva)
        private const string RingA = "#C77B6A", RingB = "#8DAE7E";            // double / triple (červená / zelená pastelka)
        private const string Mark = "#F2C94C";                                 // doporučená cesta k zavření

        private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        private static (double X, double Y) P(double r, double deg)
        {
            var a = deg * Math.PI / 180;
            return (C + r * Math.Cos(a), C + r * Math.Sin(a));
        }

        /// <summary>Výseč mezikruží (oblouky lomenou čarou – stejně v appce i na webu).</summary>
        private static string Sector(double r1, double r2, double a1, double a2)
        {
            const int steps = 6;
            var pts = new List<(double, double)>();
            for (var i = 0; i <= steps; i++) pts.Add(P(r2, a1 + (a2 - a1) * i / steps));
            for (var i = steps; i >= 0; i--) pts.Add(P(r1, a1 + (a2 - a1) * i / steps));
            return "M " + string.Join(" L ", pts.Select(p => $"{F(p.Item1)} {F(p.Item2)}")) + " Z";
        }

        private static string Circle(double r) => SceneKit.Ellipse(C, C, r, r);

        /// <summary>Terč; marked = pole k vyznačení („T7“, „D20“, „Bull“…).</summary>
        public static List<SceneNode> Build(IReadOnlyCollection<string>? marked = null)
        {
            var n = new List<SceneNode>
            {
                // černé okolí s čísly (papírová verze: tmavší káva)
                new SPath(Circle(R + 22), Fill: "#3B2A1E", Stroke: Ink, StrokeWidth: 1.6)
            };
            for (var i = 0; i < 20; i++)
            {
                var num = Order[i];
                double a1 = -90 - 9 + i * 18, a2 = a1 + 18;
                var even = i % 2 == 0;
                string Fill(string name, string normal) => marked?.Contains(name) == true ? Mark : normal;
                n.Add(new SPath(Sector(ROuterBull, RTripleIn, a1, a2), Fill: Fill($"{num}", even ? LightB : LightA), Stroke: Ink, StrokeWidth: 0.8));
                n.Add(new SPath(Sector(RTripleIn, RTripleOut, a1, a2), Fill: Fill($"T{num}", even ? RingA : RingB), Stroke: Ink, StrokeWidth: 0.8));
                n.Add(new SPath(Sector(RTripleOut, RDoubleIn, a1, a2), Fill: Fill($"{num}", even ? LightB : LightA), Stroke: Ink, StrokeWidth: 0.8));
                n.Add(new SPath(Sector(RDoubleIn, RDoubleOut, a1, a2), Fill: Fill($"D{num}", even ? RingA : RingB), Stroke: Ink, StrokeWidth: 0.8));
                // číslo v černém okolí
                var (tx, ty) = P(R + 11, (a1 + a2) / 2);
                var label = num.ToString(CultureInfo.InvariantCulture);
                n.Add(new SText(tx - label.Length * 3.6, ty + 5, label, 13, "#F5F0DC"));
            }
            n.Add(new SPath(Circle(ROuterBull), Fill: marked?.Contains("25") == true ? Mark : RingB, Stroke: Ink, StrokeWidth: 0.9));
            n.Add(new SPath(Circle(RBull), Fill: marked?.Contains("Bull") == true ? Mark : RingA, Stroke: Ink, StrokeWidth: 0.9));
            return n;
        }

        /// <summary>Ťuknutí v souřadnicích plátna (0–Size) → pole. null = mimo terč (i v černém okolí).</summary>
        public static DartHit? Hit(double x, double y)
        {
            double dx = x - C, dy = y - C;
            var r = Math.Sqrt(dx * dx + dy * dy);
            if (r > RDoubleOut + 4) return null;          // malá rezerva na tlustý prst
            if (r <= RBull + 1) return new("Bull", 50);
            if (r <= ROuterBull) return new("25", 25);
            var deg = (Math.Atan2(dy, dx) * 180 / Math.PI + 90 + 9 + 360) % 360;
            var num = Order[(int)(deg / 18) % 20];
            if (r >= RTripleIn && r <= RTripleOut) return new($"T{num}", 3 * num);
            if (r >= RDoubleIn) return new($"D{num}", 2 * num);
            return new($"{num}", num);
        }

        /// <summary>Pole z návrhu zavření („T20 T7 D20“ → T20, T7, D20) k vyznačení na terči.</summary>
        public static HashSet<string> RouteFields(string? hint)
        {
            var set = new HashSet<string>();
            if (hint == null || !hint.StartsWith("Zavři: ", StringComparison.Ordinal)) return set;
            foreach (var part in hint["Zavři: ".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries)) set.Add(part);
            return set;
        }
    }
}
