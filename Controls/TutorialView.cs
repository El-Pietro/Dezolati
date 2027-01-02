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
            "akce" => AkcePreview(),
            "global" => GlobalPreview(),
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
        stack.Add(Line("🍺 Ondrášek", "před 20 min"));
        stack.Add(Line("🥃 Novas", "před 5 min"));
        stack.Add(new Label { Text = "Teď nepijí", FontFamily = "Caveat", FontSize = Font("FontLabel"), TextColor = Res<Color>("InkSoft"), Margin = new Thickness(0, 6, 0, 0) });
        stack.Add(Line("Kláruš", null));
        return stack;
    }

    private static View Best()
    {
        var stack = new VerticalStackLayout { Spacing = 2 };
        var t = new FormattedString();
        t.Spans.Add(new Span { Text = "🏆 Nejvíc piješ s: ", FontFamily = "Caveat", FontSize = Font("FontSmall"), TextColor = Res<Color>("InkSoft") });
        t.Spans.Add(new Span { Text = "Ondrášek 14 · Novas 9 · Bílas 6", FontFamily = "Caveat", FontSize = Font("FontSmall"), TextColor = Res<Color>("Ink") });
        stack.Add(new Label { FormattedText = t, Padding = new Thickness(3, 0, 12, 0) });
        stack.Add(Line("🥇 Ondrášek", "14 večerů"));
        stack.Add(Line("🥈 Novas", "9 večerů"));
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
        stack.Add(Line("1. Ondrášek  ⠿", "podrž a přetáhni"));
        stack.Add(Line("2. Novas  ⠿", null));
        return stack;
    }

    private static readonly Color Wood = Color.FromArgb("#4D2710");
    private static readonly Color Paper = Color.FromArgb("#F5F5DC");

    private static View AkcePreview()
    {
        var bar = new Grid { ColumnSpacing = 4, Padding = 5, BackgroundColor = Wood };
        var names = new[] { "Hospody", "Hry", "Akce", "Přátelé" };
        for (var i = 0; i < 4; i++)
        {
            bar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var on = i == 2;
            var cell = new Grid();
            cell.Add(new Border
            {
                Stroke = Paper, StrokeThickness = on ? 2.5 : 1.5, StrokeShape = new RoundRectangle { CornerRadius = 6 },
                BackgroundColor = on ? Color.FromArgb("#33F5F5DC") : Colors.Transparent, Opacity = on ? 1 : 0.55,
                Content = new Label { Text = names[i], FontFamily = "Caveat", FontSize = Font("FontSmall"), TextColor = Paper,
                                      HorizontalTextAlignment = TextAlignment.Center, Padding = new Thickness(0, 2) }
            });
            if (on) cell.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#B23A2B"), StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 },
                HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, -9, -4, 0), Padding = new Thickness(5, 0),
                Content = new Label { Text = "nové", FontSize = 11, TextColor = Colors.White }
            });
            bar.Add(cell, i, 0);
        }
        var stack = new VerticalStackLayout { Spacing = 1 };
        stack.Add(new Border { Content = bar, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 6 }, Margin = new Thickness(0, 8, 0, 2) });
        stack.Add(Sec("🎸 Zábavy v okolí"));
        stack.Add(Rich(("Jedovnice", 'b'), (" – ples Bivojanky", 'n'), (" · 17 km", 's')));
        stack.Add(Sec("🏜️ Suchý únor 2027"));
        stack.Add(Rich(("Ondrášek – přihlášen · Kláruš – přihlášena", 'n')));
        stack.Add(Sec("🍻 S kámoši"));
        stack.Add(Small("Pozvánky do hospody · Akce u kámošů"));
        return stack;
    }

    private static View ZabavyPreview()
    {
        var stack = new VerticalStackLayout { Spacing = 0 };
        stack.Add(Chips(("Víkend", false), ("14 dní", true), ("30 km", false)));
        stack.Add(Small("pátek 15. 1. · 20:00"));
        stack.Add(Rich(("Jedovnice", 'u'), (" – ples Bivojanky", 'n')));
        stack.Add(Small("Arcus · 17 km"));
        stack.Add(Small("sobota 23. 1. · 20:00"));
        stack.Add(Rich(("Blansko", 'u'), (" – Skautský ples", 'n')));
        stack.Add(Small("Akcent · 14 km"));
        stack.Add(Chips(("📍 Na mapě", true), ("⭐ Uložit na mapu", false)));
        return stack;
    }

    private static View Suchy()
    {
        var stack = new VerticalStackLayout { Spacing = 0 };
        stack.Add(Sec("🏜️ Suchý únor 2027"));
        stack.Add(Rich(("Ty – drží 12 dní", 'n')));
        stack.Add(Rich(("Ondrášek – drží 12 dní", 'n')));
        stack.Add(Rich(("Kláruš – drží 12 dní", 'n')));
        stack.Add(Rich(("Novas – 💀 vypadl 5. 2.", 'n')));
        stack.Add(Small("+ 23 dalších lidí v appce"));
        var c = Chips(("Jdu do toho 🏜️", true)); c.HorizontalOptions = LayoutOptions.Center;
        stack.Add(c);
        return stack;
    }

    private static View RocenkaPreview()
    {
        var card = new VerticalStackLayout { Spacing = 0 };
        card.Add(new Label { Text = "Tvůj rok 2026", FontFamily = "CaveatBold", FontSize = Font("FontHeading"), TextColor = Res<Color>("Ink"), HorizontalTextAlignment = TextAlignment.Center });
        card.Add(new Label { Text = "🍺 48 · 🍷 6 · 🥃 11", FontFamily = "Caveat", FontSize = Font("FontBody"), TextColor = Res<Color>("Ink"), HorizontalTextAlignment = TextAlignment.Center });
        card.Add(Rich(true, ("🏠 Hospoda roku: ", 'n'), ("U Peťky", 'b')));
        card.Add(Rich(true, ("🤝 Parťák roku: ", 'n'), ("Ondrášek", 'b')));
        card.Add(Small("Bílas by tohle nedal.", center: true));
        var stack = new VerticalStackLayout { Spacing = 4 };
        stack.Add(new Border
        {
            Content = card, Stroke = Res<Color>("PencilFaint"), StrokeThickness = 1.5, StrokeDashArray = new DoubleCollection { 4, 3 },
            StrokeShape = new RoundRectangle { CornerRadius = 8 }, BackgroundColor = Color.FromArgb("#FFFDF0"), Padding = new Thickness(8, 4)
        });
        var c = Chips(("📤 Poslat jako obrázek", true)); c.HorizontalOptions = LayoutOptions.Center;
        stack.Add(c);
        return stack;
    }

    private static View WidgetPreview()
    {
        var home = new VerticalStackLayout { Spacing = 6, Padding = 8 };
        var w1 = new VerticalStackLayout { Spacing = 0 };
        w1.Add(Rich(("Dnes", 'b'), ("  5 kousků · 0,9 ‰", 's')));
        w1.Add(Chips(("🍺", false), ("🍷", false), ("🥃", false), ("🍹", false)));
        home.Add(Tile(w1));
        home.Add(Tile(Rich(("🍻 Pijou: Kláruš 🍺 · ElmoS 🥃", 'n'))));
        var stack = new VerticalStackLayout { Spacing = 4 };
        stack.Add(new Border { Content = home, BackgroundColor = Wood, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 10 } });
        stack.Add(Small("jen v appce pro Android", center: true));
        return stack;
    }

    private static View GlobalPreview()
    {
        var stack = new VerticalStackLayout { Spacing = 0 };
        stack.Add(Chips(("Všichni", true), ("Jen kámoši", false), ("Měsíc", true)));
        stack.Add(Sec("🏆 Síň slávy"));
        stack.Add(Rich(("🥇 ElmoS", 'n'), ("  (41 kousků)", 's')));
        stack.Add(Rich(("🥈 Bílas", 'n'), ("  (33)", 's')));
        stack.Add(Rich(("🥉 Novas", 'n'), ("  (27)", 's')));
        stack.Add(Rich(("🍺 Alkoholik dne: ", 'n'), ("Kláruš", 'b')));
        return stack;
    }

    private static View Tile(View content) => new Border
    {
        Content = content, BackgroundColor = Paper, StrokeThickness = 0, StrokeShape = new RoundRectangle { CornerRadius = 8 }, Padding = new Thickness(8, 4)
    };

    private static Label Sec(string text) => new()
    {
        Text = text, FontFamily = "Caveat", FontSize = Font("FontLabel"), TextColor = Res<Color>("Ink"), Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(3, 0, 12, 0)
    };

    private static Label Rich(params (string Text, char Style)[] parts) => Rich(false, parts);

    /// <summary>n = obyčejně, b = tučně, u = tučně podtržené, s = šedivě menší.</summary>
    private static Label Rich(bool center, params (string Text, char Style)[] parts)
    {
        var f = new FormattedString();
        foreach (var (text, st) in parts)
            f.Spans.Add(new Span
            {
                Text = text, FontFamily = st is 'b' or 'u' ? "CaveatBold" : "Caveat", FontSize = Font("FontSmall"),
                TextColor = Res<Color>(st == 's' ? "InkSoft" : "Ink"), TextDecorations = st == 'u' ? TextDecorations.Underline : TextDecorations.None
            });
        return new Label { FormattedText = f, Padding = new Thickness(3, 0, 12, 0), HorizontalTextAlignment = center ? TextAlignment.Center : TextAlignment.Start };
    }

    private static HorizontalStackLayout Chips(params (string Text, bool On)[] chips)
    {
        var row = new HorizontalStackLayout { Spacing = 6, Margin = new Thickness(0, 4) };
        foreach (var (text, on) in chips)
            row.Add(new Border
            {
                Stroke = Res<Color>(on ? "Pencil" : "PencilFaint"), StrokeThickness = 1.5, StrokeShape = new RoundRectangle { CornerRadius = 14 },
                BackgroundColor = on ? Color.FromArgb("#E9D8BE") : Color.FromArgb("#ECECE0"), Padding = new Thickness(10, 0),
                Content = new Label { Text = text, FontFamily = "Caveat", FontSize = Font("FontSmall"), TextColor = Res<Color>("Ink"), Padding = new Thickness(2, 0, 8, 0) }
            });
        return row;
    }

    private static View Misc16()
    {
        var stack = new VerticalStackLayout { Spacing = 0 };
        stack.Add(Rich(("🔊 ", 'n'), ("pšš", 'b'), (" – kámoš si s tebou připíjí", 'n')));
        stack.Add(Rich(("🏆 U Peťky", 'n'), ("  (12 návštěv · 30 kousků)", 's')));
        stack.Add(Rich(("⏰ Už 30 minut nic?", 'n'), ("  (i na webu)", 's')));
        stack.Add(Rich(("🔗 Tvoje hospoda + mapa = ", 'n'), ("jedna", 's')));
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
