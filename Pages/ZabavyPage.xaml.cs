using Dezolati.Controls;
using Dezolati.Services;

namespace Dezolati.Pages;

/// <summary>Všechny zábavy kapel: filtry (víkend / 14 dní / vše, vzdálenost, kapely) a tabulka po dnech.</summary>
public partial class ZabavyPage : ContentPage
{
    private List<Zabava> all = new();
    private int days = Preferences.Get("zabavy_dni", 14);
    private double km = Preferences.Get("zabavy_km", 30.0);
    private HashSet<string> hidden = Zabavy.HiddenBands;

    public ZabavyPage()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        all = await Zabavy.GetAsync();
        Render();
    }

    private PencilButton Chip(string text, bool on, Action click)
    {
        var b = new PencilButton { Text = text, Variant = on ? PencilVariant.Primary : PencilVariant.Secondary, Opacity = on ? 1 : 0.5 };
        b.SetDynamicResource(PencilButton.FontSizeProperty, "FontButtonSmall");
        b.SetDynamicResource(HeightRequestProperty, "ButtonHeightSmall");
        b.Clicked += (_, _) => { click(); Render(); };
        return b;
    }

    private void Render()
    {
        WhenRow.Clear();
        var whens = new[] { (0, "Víkend"), (14, "14 dní"), (365, "Vše") };
        for (var i = 0; i < whens.Length; i++)
        {
            var (d, t) = whens[i];
            WhenRow.Add(Chip(t, days == d, () => { days = d; Preferences.Set("zabavy_dni", d); }), i, 0);
        }
        KmRow.Clear();
        var kms = new[] { (15.0, "15 km"), (30.0, "30 km"), (60.0, "60 km"), (0.0, "Vše") };
        for (var i = 0; i < kms.Length; i++)
        {
            var (k, t) = kms[i];
            KmRow.Add(Chip(t, km == k, () => { km = k; Preferences.Set("zabavy_km", k); }), i, 0);
        }
        BandsRow.Clear();
        BandsRow.RowDefinitions.Clear();
        var bands = Zabavy.Bands(all);
        for (var i = 0; i < bands.Count; i++)
        {
            var band = bands[i];
            if (i % 3 == 0) BandsRow.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var b = Chip(band, !hidden.Contains(band), () =>
            {
                if (!hidden.Remove(band)) hidden.Add(band);
                Zabavy.HiddenBands = hidden;
            });
            BandsRow.Add(b, i % 3, i / 3);
        }

        ListBox.Clear();
        var list = Zabavy.Filter(all, days, km, hidden);
        if (list.Count == 0)
        {
            ListBox.Add(new Label { Text = all.Count == 0 ? "Seznam se ještě nestáhl – zkus to za chvíli." : "Nic. Zkus širší filtr.", Style = AkceHub.AppStyle("Small"), TextColor = AkceHub.AppColor("InkSoft"), Margin = new Thickness(0, 12) });
            return;
        }
        foreach (var day in list.GroupBy(x => x.Z.Day))
        {
            ListBox.Add(new Label { Text = Zabavy.DayHeader(day.Key), Style = AkceHub.AppStyle("Heading"), Margin = new Thickness(0, 10, 0, 0) });
            foreach (var (z, dist) in day)
            {
                // tabulka: čas | kde – co (kapela malým) | km
                var row = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitionCollection(new ColumnDefinition(52), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)),
                    ColumnSpacing = 6, Padding = new Thickness(0, 3)
                };
                row.Add(new Label { Text = z.Time ?? "–", Style = AkceHub.AppStyle("Small"), VerticalOptions = LayoutOptions.Start }, 0, 0);
                var mid = new VerticalStackLayout { Spacing = 0 };
                var t = new FormattedString();
                t.Spans.Add(new Span { Text = z.Where, FontFamily = "CaveatBold", FontSize = AkceHub.AppFont("FontBody"), TextColor = AkceHub.AppColor("Ink"), TextDecorations = TextDecorations.Underline });
                t.Spans.Add(new Span { Text = $" – {z.What}", FontFamily = "Caveat", FontSize = AkceHub.AppFont("FontBody"), TextColor = AkceHub.AppColor("Ink") });
                mid.Add(new Label { FormattedText = t, Padding = new Thickness(3, 0, 12, 0) });
                mid.Add(new Label { Text = $"{z.Band}{(Zabavy.IsSaved(z) ? " · 📍 na mapě" : "")}{(z.Ocr ? " · *" : "")}", Style = AkceHub.AppStyle("Small"), TextColor = AkceHub.AppColor("InkSoft") });
                row.Add(mid, 1, 0);
                row.Add(new Label { Text = dist is double d ? $"{d:0} km" : "", Style = AkceHub.AppStyle("Small"), VerticalOptions = LayoutOptions.Start }, 2, 0);
                var tap = new TapGestureRecognizer();
                var (zz, kk) = (z, dist);
                tap.Tapped += async (_, _) => { await ZabavaDetail.ShowAsync(this, zz, kk); Render(); };
                row.GestureRecognizers.Add(tap);
                ListBox.Add(row);
            }
        }
        ListBox.Add(new Label
        {
            Text = "Termíny z webů kapel. * = přečteno z obrázku, může být nepřesné. Ťukni na akci pro detail a mapu.",
            Style = AkceHub.AppStyle("Small"), TextColor = AkceHub.AppColor("InkSoft"), Margin = new Thickness(0, 14, 0, 0)
        });
    }

    private void OnZpetClicked(object sender, EventArgs e) => OnBackButtonPressed();

    protected override bool OnBackButtonPressed()
    {
        if (Listek.DismissActive()) return true;
        Dispatcher.Dispatch(async () => await Shell.Current.GoToAsync("//AkceHub"));
        return true;
    }
}
