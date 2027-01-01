using Dezolati.Services;
using Microsoft.Maui.Controls.Shapes;

namespace Dezolati.Controls;

/// <summary>Tutoriál k novinkám: lístky za sebou s kresleným náhledem (Services/Tutorial.cs).</summary>
public static class TutorialView
{
    public static async Task ShowAsync(Page page, TutorialStep[] steps)
    {
        // jeden lístek, kroky se v něm prolínají (žádné zavírání a otevírání mezi kroky)
        await Listek.ShowStepsAsync(page, steps
            .Select((s, i) => ($"{s.Title}  ({i + 1}/{steps.Length})", (string?)s.Text, (View?)Preview(s.Preview)))
            .ToList());
    }

    private static View Preview(string kind)
    {
        View content = kind switch
        {
            "pub" => Pub(),
            "friends" => Friends(),
            "best" => Best(),
            "place" => PlacePreview(),
            "aerial" => Aerial(),
            "misc" => Misc(),
            "suchy" => Suchy(),
            "rocenka" => RocenkaPreview(),
            "widget" => WidgetPreview(),
            "misc16" => Misc16(),
            "zabavy" => ZabavyPreview(),
            _ => ListekPreview()
        };
        // náhled jako výstřižek papíru
        return new Border
        {
            Content = content,
            Stroke = Res<Color>("PencilFaint"), StrokeThickness = 1.5, StrokeShape = new RoundRectangle { CornerRadius = 8 },
            BackgroundColor = Color.FromArgb("#FAF9EA"), Padding = new Thickness(12, 8), Margin = new Thickness(0, 0, 0, 4),
            InputTransparent = true
        };
    }

    private static View Pub()
    {
        var icon = new Grid { WidthRequest = 82, HeightRequest = 76, HorizontalOptions = LayoutOptions.Center };
        var rotated = new Grid { Rotation = -9, WidthRequest = 75, HeightRequest = 70, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.End };
        rotated.Add(new GraphicsView { Drawable = new SceneDrawable { Scene = PubIcon.Build, Width = PubIcon.W, Height = PubIcon.H } });
        rotated.Add(new Label
        {
            Text = "HOSPODA", FontFamily = "Caveat", FontSize = 10, Padding = 0, TextColor = Res<Color>("Ink"),
            HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start, WidthRequest = 32, HeightRequest = 13,
            Margin = new Thickness(17.3, 20.6, 0, 0), HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center
        });
        icon.Add(rotated);
        icon.Add(new Border
        {
            BackgroundColor = Res<Color>("Pencil"), StrokeThickness = 0, StrokeShape = new Ellipse(),
            WidthRequest = 24, HeightRequest = 24, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start,
            Content = new Label { Text = "3", TextColor = Color.FromArgb("#F5F5DC"), FontFamily = "OpenSansSemibold", FontSize = 13, Padding = 0,
                                  HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center }
        });
        var stack = new VerticalStackLayout { Spacing = 2 };
        stack.Add(icon);
        stack.Add(Small("3 kámoši sedí s tebou", center: true));
        return stack;
    }

    private static View Friends()
    {
        var stack = new VerticalStackLayout { Spacing = 0 };
        var head = new FormattedString();
        head.Spans.Add(new Span { Text = "U Peťky", FontFamily = "Caveat", FontSize = Font("FontLabel"), TextColor = Res<Color>("Pencil"), TextDecorations = TextDecorations.Underline });
        head.Spans.Add(new Span { Text = "  (i ty)", FontFamily = "Caveat", FontSize = Font("FontSmall"), TextColor = Res<Color>("InkSoft") });
        stack.Add(new Label { FormattedText = head });
        stack.Add(Small("dohromady 11 piv, 3 panáky"));
        stack.Add(Line("🍺 Denda", "před 20 min"));
        stack.Add(Line("🥃 Figo", "před 5 min"));
        stack.Add(new Label { Text = "Teď nepijí", FontFamily = "Caveat", FontSize = Font("FontLabel"), TextColor = Res<Color>("InkSoft"), Margin = new Thickness(0, 6, 0, 0) });
        stack.Add(Line("Arthur", null));
        return stack;
    }

    private static View Best()
    {
        var stack = new VerticalStackLayout { Spacing = 2 };
        var t = new FormattedString();
        t.Spans.Add(new Span { Text = "🏆 Nejvíc piješ s: ", FontFamily = "Caveat", FontSize = Font("FontSmall"), TextColor = Res<Color>("InkSoft") });
        t.Spans.Add(new Span { Text = "Denda 14 · Figo 9 · Bílas 6", FontFamily = "Caveat", FontSize = Font("FontSmall"), TextColor = Res<Color>("Ink") });
        stack.Add(new Label { FormattedText = t, Padding = new Thickness(3, 0, 12, 0) });
        stack.Add(Line("🥇 Denda", "14 večerů"));
        stack.Add(Line("🥈 Figo", "9 večerů"));
        stack.Add(Line("🥉 Bílas", "6 večerů"));
        return stack;
    }

    private static View PlacePreview()
    {
        var stack = new VerticalStackLayout { Spacing = 6 };
        stack.Add(Small("📍 U Peťky ✎ · ≈ 0,8 ‰", center: true));
        stack.Add(Chip("U Peťky · 20 m", true));
        stack.Add(Chip("Vybrat na mapě…", false));
        return stack;
    }

    private static View Aerial()
    {
        var row = new HorizontalStackLayout { Spacing = 10, HorizontalOptions = LayoutOptions.Center };
        row.Add(Pill("🗺️ Mapa"));
        row.Add(new Label { Text = "⇄", FontSize = 22, TextColor = Res<Color>("InkSoft"), VerticalOptions = LayoutOptions.Center });
        row.Add(Pill("✈️ Letecká"));
        var stack = new VerticalStackLayout { Spacing = 4 };
        stack.Add(row);
        stack.Add(Small("© ČÚZK · © Esri", center: true));
        return stack;
    }

    private static View Misc()
    {
        var stack = new VerticalStackLayout { Spacing = 0 };
        stack.Add(Small("🌍 Wien · Salzburg · Bayern… hospody i venku", center: true));
        stack.Add(Line("1. Denda  ⠿", "podrž a přetáhni"));
        stack.Add(Line("2. Figo  ⠿", null));
        return stack;
    }

    private static View Suchy()
    {
        var stack = new VerticalStackLayout { Spacing = 2 };
        stack.Add(Small("🏜️ Suchý únor 2027"));
        stack.Add(Line("Ty", "drží 12 dní"));
        stack.Add(Line("Denda", "drží 12 dní"));
        stack.Add(Line("Figo", "💀 vypadl 5. 2."));
        return stack;
    }

    private static View RocenkaPreview()
    {
        var stack = new VerticalStackLayout { Spacing = 2 };
        stack.Add(Small("Tvůj rok 2026 🍻", center: true));
        stack.Add(Line("🍺 48 piv", "🍷 6 vín"));
        stack.Add(Line("Hospoda roku", "U Peťky"));
        stack.Add(Line("Parťák roku", "Denda"));
        return stack;
    }

    private static View WidgetPreview()
    {
        var stack = new VerticalStackLayout { Spacing = 6 };
        stack.Add(Line("Dnes", "5 kousků"));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitionCollection(new(GridLength.Star), new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)), ColumnSpacing = 6 };
        var emojis = new[] { "🍺", "🍷", "🥃", "🍹" };
        for (var i = 0; i < emojis.Length; i++) grid.Add(Chip(emojis[i], false), i, 0);
        stack.Add(grid);
        return stack;
    }

    private static View ZabavyPreview()
    {
        var stack = new VerticalStackLayout { Spacing = 2 };
        stack.Add(Small("🎸 Zábavy v okolí"));
        stack.Add(Line("so 23. 1.", "Blansko – Skautský ples"));
        stack.Add(Line("pá 29. 1.", "Jedovnice – ples SK"));
        stack.Add(Line("so 30. 1.", "Sloup – farní ples"));
        return stack;
    }

    private static View Misc16()
    {
        var stack = new VerticalStackLayout { Spacing = 0 };
        stack.Add(Small("🔊 pšš – kámoš si s tebou připíjí", center: true));
        stack.Add(Line("🏆 U Peťky", "12 návštěv"));
        stack.Add(Small("⏰ Už 30 minut nic? (i na webu)", center: true));
        return stack;
    }

    private static View Chip(string text, bool primary) => new Border
    {
        Stroke = Res<Color>(primary ? "Pencil" : "PencilFaint"), StrokeThickness = 1.5, StrokeShape = new RoundRectangle { CornerRadius = 14 },
        BackgroundColor = primary ? Color.FromArgb("#E9D8BE") : Color.FromArgb("#ECECE0"), Padding = new Thickness(10, 2),
        Content = new Label { Text = text, FontFamily = "Caveat", FontSize = Font("FontBody"), TextColor = Res<Color>("Ink"),
                              HorizontalTextAlignment = TextAlignment.Center, Padding = new Thickness(3, 0, 12, 0) }
    };

    private static View Pill(string text) => new Border
    {
        Stroke = Res<Color>("Pencil"), StrokeThickness = 1.5, StrokeShape = new RoundRectangle { CornerRadius = 16 },
        BackgroundColor = Color.FromArgb("#F5F5DC"), Padding = new Thickness(8, 2),
        Content = new Label { Text = text, FontFamily = "Caveat", FontSize = 20, TextColor = Res<Color>("Ink"), Padding = new Thickness(2, 0, 10, 0) }
    };

    private static View ListekPreview()
    {
        var stack = new VerticalStackLayout { Spacing = 4 };
        stack.Add(Small("📍 U Peťky · ≈ 0,8 ‰ · střízlivý ve 2:30", center: true));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitionCollection(new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)), ColumnSpacing = 12 };
        var rows = new (string Name, int Count, int Kind)[] { ("Pívo", 7, 0), ("Panáky", 2, 2) };
        for (var i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var name = new FormattedString();
            name.Spans.Add(new Span { Text = rows[i].Name, FontFamily = "Caveat", FontSize = Font("FontHeading"), TextColor = Res<Color>("Ink") });
            name.Spans.Add(new Span { Text = "  " + rows[i].Count, FontFamily = "Caveat", FontSize = Font("FontSmall"), TextColor = Res<Color>("InkSoft") });
            grid.Add(new Label { FormattedText = name, Padding = new Thickness(3, 0, 12, 0) }, 0, i);
            grid.Add(new GraphicsView
            {
                Drawable = new CarkyDrawable { Count = rows[i].Count, Day = new DateTime(2026, 12, 31), Kind = rows[i].Kind },
                HeightRequest = CarkyDrawable.HeightFor(rows[i].Count, 160), Margin = new Thickness(0, 4, 0, 0)
            }, 1, i);
        }
        stack.Add(grid);
        return stack;
    }

    private static Label Line(string name, string? note)
    {
        var t = new FormattedString();
        t.Spans.Add(new Span { Text = name, FontFamily = "Caveat", FontSize = Font("FontHeading"), TextColor = Res<Color>("Ink") });
        if (note != null) t.Spans.Add(new Span { Text = $"  ({note})", FontFamily = "Caveat", FontSize = Font("FontSmall"), TextColor = Res<Color>("InkSoft") });
        return new Label { FormattedText = t, Padding = new Thickness(3, 0, 12, 0) };
    }

    private static Label Small(string text, bool center = false) => new()
    {
        Text = text, FontFamily = "Caveat", FontSize = Font("FontSmall"), TextColor = Res<Color>("InkSoft"),
        Padding = new Thickness(3, 0, 12, 0), HorizontalTextAlignment = center ? TextAlignment.Center : TextAlignment.Start,
        HorizontalOptions = LayoutOptions.Fill
    };

    private static double Font(string key) => Application.Current?.Resources.TryGetValue(key, out var v) == true && v is double d ? d : 20;

    private static T? Res<T>(string key) where T : class =>
        Application.Current?.Resources.TryGetValue(key, out var v) == true ? v as T : null;
}
