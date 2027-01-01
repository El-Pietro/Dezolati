using Dezolati.Controls;
using Dezolati.Models;
using Dezolati.Services;

namespace Dezolati.Pages;

/// <summary>
/// Akce: 🎸 zábavy v okolí (3 nejbližší → Pages/ZabavyPage), 🏜️ Suchý únor (leden – 7. 3.),
/// pozvánky do hospody a akce u kámošů. Kámoši tak zůstanou jen kámoši.
/// </summary>
public partial class AkceHub : ContentPage
{
    public AkceHub()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        AkceText(AkceService.Mine);
        _ = AkceService.LoadMineAsync().ContinueWith(t => { if (t.IsCompletedSuccessfully) MainThread.BeginInvokeOnMainThread(() => AkceText(t.Result)); });
        _ = RefreshInvitesAsync();
        _ = LoadSuchyAsync();
        await LoadZabavyAsync();
    }

    // ---------------- zábavy ----------------

    private async Task LoadZabavyAsync()
    {
        ZabavyBox.Clear();
        List<(Zabava Z, double? Km)> near;
        try { near = Zabavy.Near(await Zabavy.GetAsync(), 14, 35); }
        catch { near = new(); }
        if (near.Count == 0)
        {
            ZabavyBox.Add(new Label { Text = "V okolí teď nic. Ťukni na Všechny zábavy a rozšiř filtr.", Style = AppStyle("Small"), TextColor = AppColor("InkSoft") });
            return;
        }
        foreach (var (z, km) in near.Take(3))
        {
            var row = ZabavaRow(z, km);
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await ZabavaDetail.ShowAsync(this, z, km);
            row.GestureRecognizers.Add(tap);
            ZabavyBox.Add(row);
        }
    }

    /// <summary>Řádek: „so 16. 1. 20:00“ nahoře malým, pod tím „Svitávka – ples SK · Arcus · 5 km“.</summary>
    internal static View ZabavaRow(Zabava z, double? km)
    {
        var box = new VerticalStackLayout { Spacing = 0, Margin = new Thickness(0, 2) };
        box.Add(new Label { Text = $"{Zabavy.DayHeader(z.Day)}{(z.Time != null ? " · " + z.Time : "")}", Style = AppStyle("Small"), TextColor = AppColor("InkSoft") });
        var t = new FormattedString();
        t.Spans.Add(new Span { Text = z.Where, FontFamily = "CaveatBold", FontSize = AppFont("FontBody"), TextColor = AppColor("Ink") });
        t.Spans.Add(new Span { Text = $" – {z.What}", FontFamily = "Caveat", FontSize = AppFont("FontBody"), TextColor = AppColor("Ink") });
        t.Spans.Add(new Span { Text = $"  {z.Band}{(km is double k ? $" · {k:0} km" : "")}{(z.Ocr ? " *" : "")}", FontFamily = "Caveat", FontSize = AppFont("FontSmall"), TextColor = AppColor("InkSoft") });
        box.Add(new Label { FormattedText = t, Padding = new Thickness(3, 0, 12, 0) });
        return box;
    }

    private async void OnAllZabavyClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync("//Zabavy");

    // ---------------- pozvánky, akce u kámošů ----------------

    private void AkceText(List<AkceInfo> mine)
    {
        var waiting = mine.Count(a => !a.Over && a.MyStatus is null or "wait");
        var running = mine.Any(a => a.Going && a.Running);
        AkceButton.Text = running ? "Akce právě běží 🎉" : waiting > 0 ? $"Akce u kámošů ({waiting} čeká) 🎉" : "Akce u kámošů (beta) 🎉";
        AkceButton.Variant = running || waiting > 0 ? PencilVariant.Primary : PencilVariant.Secondary;
    }

    private async Task RefreshInvitesAsync()
    {
        try
        {
            await Pozvani.MineAsync();
            FriendBadge.SetInvites(Pozvani.WaitingCount);
            var n = Pozvani.WaitingCount;
            InvitesButton.Text = n > 0 ? $"Pozvánky ({n} čeká)" : "Pozvánky do hospody";
            InvitesButton.Variant = n > 0 ? PencilVariant.Primary : PencilVariant.Secondary;
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Pozvánky: {ex.Message}"); }
    }

    private async void OnInvitesClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync("//Pozvanky");
    private async void OnAkceClicked(object? sender, EventArgs e) => await Shell.Current.GoToAsync("//Akce");

    // ---------------- Suchý únor ----------------

    private List<SuchyEntry> suchy = new();
    private HashSet<string> circle = new();
    private Dictionary<string, string> nicks = new();

    private async Task LoadSuchyAsync()
    {
        if (SuchyUnor.ActiveYear is not int year) { SuchyBox.IsVisible = false; return; }
        try
        {
            suchy = await SuchyUnor.GetAsync(year);
            circle = await GlobalStats.MyCircleAsync();   // kámoši z adresáře (bez čtení navíc)
            nicks = await GlobalStats.NicksAsync();
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Suchý únor: {ex.Message}"); return; }
        RenderSuchy(year);
    }

    private string Nick(string uid, string fallback) => uid == AuthSession.Uid ? "Ty" : nicks.GetValueOrDefault(uid, fallback);

    private void RenderSuchy(int year)
    {
        SuchyBox.Clear();
        SuchyBox.IsVisible = true;
        var me = AuthSession.Uid;
        var joined = suchy.Any(e => e.Uid == me);

        var head = new Label { Text = $"🏜️ Suchý únor {year}", Style = AppStyle("Heading"), TextDecorations = suchy.Count > 0 ? TextDecorations.Underline : TextDecorations.None };
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await ShowSuchyAllAsync(year);
        head.GestureRecognizers.Add(tap);
        SuchyBox.Add(head);

        if (!SuchyUnor.Started(year))
            SuchyBox.Add(new Label { Text = "Od 1. 2. kdo si cokoli zapíše, vypadne – a kámoši se to dozví.", Style = AppStyle("Small"), TextColor = AppColor("InkSoft") });

        foreach (var e in SuchyUnor.Ranked(suchy.Where(x => circle.Contains(x.Uid)), year).Take(6))
            SuchyBox.Add(new Label { Text = $"{Nick(e.Uid, e.Nick)} – {SuchyUnor.Status(e, year)}", Style = AppStyle("Small") });
        var others = suchy.Count(x => !circle.Contains(x.Uid));
        if (others > 0)
            SuchyBox.Add(new Label { Text = $"+ {Cz.Plural(others, "další člověk", "další lidi", "dalších lidí")} v appce", Style = AppStyle("Small"), TextColor = AppColor("InkSoft") });

        if (!joined && SuchyUnor.JoinOpen(year))
        {
            var b = new PencilButton { Text = "Jdu do toho 🏜️", Variant = PencilVariant.Secondary };
            b.SetDynamicResource(PencilButton.FontSizeProperty, "FontButtonSmall");
            b.SetDynamicResource(HeightRequestProperty, "ButtonHeightSmall");
            b.Clicked += async (_, _) => await JoinSuchyAsync(year);
            SuchyBox.Add(b);
        }
    }

    private async Task JoinSuchyAsync(int year)
    {
        if (await Listek.ShowAsync(this, $"Suchý únor {year}",
                "Celý únor ani kapka. První zápis v únoru = vypadneš a kámošům přijde oznámení. Odhlásit se nejde.",
                ("Jdu do toho", PencilVariant.Primary), ("Radši ne", PencilVariant.Secondary)) != "Jdu do toho") return;
        try
        {
            await SuchyUnor.JoinAsync(year);
            suchy = await SuchyUnor.GetAsync(year, force: true);
            RenderSuchy(year);
        }
        catch (Exception ex)
        {
            await Listek.AlertAsync(this, "Suchý únor", Net.IsNetworkError(ex) ? "Bez signálu to nepůjde." : ex.Message);
        }
    }

    private async Task ShowSuchyAllAsync(int year)
    {
        if (suchy.Count == 0) return;
        var ranked = SuchyUnor.Ranked(suchy, year);
        var text = string.Join("\n", ranked.Select((e, i) => $"{i + 1}. {Nick(e.Uid, e.Nick)} – {SuchyUnor.Status(e, year)}"));
        await Listek.AlertAsync(this, $"Suchý únor {year}",
            $"Drží {ranked.Count(e => e.OutDay == null)} z {suchy.Count}.\n\n{text}", "Na zdraví! (vodou)");
    }

    // ---------------- pomocné ----------------

    internal static Style? AppStyle(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var s) == true ? s as Style : null;
    internal static Color? AppColor(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var c) == true ? c as Color : null;
    internal static double AppFont(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var v) == true && v is double d ? d : 20;

    private void OnZpetClicked(object sender, EventArgs e) => OnBackButtonPressed();

    protected override bool OnBackButtonPressed()
    {
        if (Listek.DismissActive()) return true;
        Dispatcher.Dispatch(async () => await Shell.Current.GoToAsync("//MainPage"));
        return true;
    }
}
