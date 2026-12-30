using Dezolati.Controls;
using Dezolati.Models;
using Dezolati.Services;

namespace Dezolati.Pages;

/// <summary>
/// „Sedíme spolu“: kámoši ve stejné hospodě (<see cref="PubMates"/>) jako kartičky s jejich dnešními čárkami.
/// Čárky se čtou až tady (1 čtení DailyDrinks za kámoše), lístek sám platí jen počet.
/// </summary>
public partial class Spolu : ContentPage, IQueryAttributable
{
    private List<DrinkingFriend> mates = new();
    // z Kámošů: konkrétní hospoda (nemusím v ní sedět); z lístku: prázdné = kde sedím já
    private string? pubId, pubName;
    private string back = "//MainPage";

    private bool appeared;
    private int loadVersion;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (!query.ContainsKey("pubId")) return;   // návrat ze statistik kámoše → zůstat u stejné hospody
        pubId = query.TryGetValue("pubId", out var id) && id is string s && s.Length > 0 ? s : null;
        pubName = query.TryGetValue("pubName", out var n) ? n as string : null;
        back = query.TryGetValue("back", out var b) && b is string bs && bs.Length > 0 ? bs : "//MainPage";
        // při prvním otevření přijdou parametry až po OnAppearing → jinak by se ukázala „moje“ hospoda (žádná)
        if (appeared) _ = LoadAsync();
    }

    public Spolu()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        appeared = true;
        await LoadAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        appeared = false;
    }

    private async Task LoadAsync()
    {
        var version = ++loadVersion;   // pozdější načtení přebíjí dřívější (žádné zdvojené kartičky)
        var my = PubMates.MyPub();
        var id = pubId ?? my?.Id;
        var withMe = id != null && id == my?.Id;
        TitleLabel.Text = pubId != null ? pubName ?? "Hospoda" : my?.Name ?? "Hospoda";
        CardsStack.Clear();
        CheerAllButton.IsVisible = false;
        VisitedLabel.IsVisible = false;
        if (id == null)
        {
            SubLabel.Text = "Teď nesedíš v žádné hospodě.";
            return;
        }
        SubLabel.Text = "Koukám, kdo tu je…";
        try
        {
            var loaded = await PubMates.AtAsync(id, force: true);
            if (version != loadVersion) return;
            mates = loaded;
            _ = ShowVisitedAsync(id, version);
        }
        catch (Exception ex)
        {
            SubLabel.Text = Net.IsNetworkError(ex) ? "Bez signálu nevím, kdo tu sedí." : "Nepodařilo se načíst: " + ex.Message;
            return;
        }
        if (mates.Count == 0)
        {
            SubLabel.Text = withMe ? "Teď tu s tebou nikdo z kámošů nesedí." : "Teď tu nikdo z kámošů nesedí.";
            return;
        }
        SubLabel.Text = $"dnes tu {(withMe ? "s tebou " : "")}sedí {Cz.Plural(mates.Count, "kámoš", "kámoši", "kámošů")}";

        // co vypil tady (počítadlo ze serveru); kdo ho ještě nemá (pil tu jen před nasazením), tomu celý dnešní lístek
        var daily = await Task.WhenAll(mates.Select(async m =>
        {
            if (m.PubTally is { } t) return new DailyDrinksModel { Pivo = t.Pivo, Vino = t.Vino, Panaky = t.Panaky, Michacky = t.Michacky };
            try { return await PubMates.DailyOfAsync(m, force: true); }
            catch { return null; }
        }));
        if (version != loadVersion) return;
        for (var i = 0; i < mates.Count; i++) CardsStack.Add(Card(mates[i], daily[i]));
        UpdateCheerButton();
    }

    /// <summary>„Dnes tu byli i: Bílas, Figo“ – kámoši, kteří tu dnes pili a teď tu nesedí.</summary>
    private async Task ShowVisitedAsync(string id, int version)
    {
        try
        {
            var names = await PubMates.VisitedTodayAsync(id, mates.Select(m => m.Uid));
            if (version != loadVersion || names.Count == 0) return;
            VisitedLabel.Text = "Dnes tu byli i: " + string.Join(", ", names);
            VisitedLabel.IsVisible = true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Dnes tu byli: {ex.Message}");
        }
    }

    private View Card(DrinkingFriend m, DailyDrinksModel? d)
    {
        var card = new Border
        {
            Stroke = Res<Color>("PencilFaint"), StrokeThickness = 1.5,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            BackgroundColor = Color.FromArgb("#FAF9EA"), Padding = new Thickness(12, 6, 12, 8)
        };
        var stack = new VerticalStackLayout { Spacing = 0 };

        int pivo = d?.Pivo ?? 0, vino = d?.Vino ?? 0, panaky = d?.Panaky ?? 0, michacky = d?.Michacky ?? 0;
        var head = new Grid { ColumnDefinitions = new ColumnDefinitionCollection(new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)) };
        head.Add(new Label { Text = m.Nick, Style = Res<Style>("Heading"), LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 }, 0, 0);
        head.Add(new Label { Text = Cz.Souhrn(pivo, vino, panaky, michacky), Style = Res<Style>("Small"),
                             TextColor = Res<Color>("InkSoft"), VerticalOptions = LayoutOptions.Center }, 1, 0);
        stack.Add(head);

        // jeden řádek čárek na druh (jen co pil), stejná propiska jako na lístku
        var day = m.PubDayNow;
        var kinds = new (string Emoji, int Count, int Kind)[] { ("🍺", pivo, 0), ("🍷", vino, 1), ("🥃", panaky, 2), ("🍹", michacky, 3) };
        foreach (var (emoji, count, kind) in kinds.Where(k => k.Count > 0))
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitionCollection(new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)), ColumnSpacing = 6 };
            row.Add(new Label { Text = emoji, FontSize = 16, Padding = 0, VerticalOptions = LayoutOptions.Start, Margin = new Thickness(0, 8, 0, 0) }, 0, 0);
            var view = new GraphicsView { Drawable = new CarkyDrawable { Count = count, Day = day, Kind = kind }, HeightRequest = CarkyDrawable.HeightFor(count, 240) };
            view.SizeChanged += (_, _) => { if (view.Width > 0) view.HeightRequest = CarkyDrawable.HeightFor(count, view.Width); };
            row.Add(view, 1, 0);
            stack.Add(row);
        }
        if (d == null) stack.Add(new Label { Text = "(lístek se nepodařilo načíst)", Style = Res<Style>("Small"), TextColor = Res<Color>("InkSoft") });

        var since = (m.PubTally == null && d != null ? "za celý den · " : "") + (m.SessionStartedAt is DateTime s ? $"pije od {s.ToLocalTime():H:mm} · " : "");
        stack.Add(new Label { Text = $"{since}naposledy {m.LastDrinkAt.ToLocalTime():H:mm}", Style = Res<Style>("Small"), TextColor = Res<Color>("InkSoft") });
        card.Content = stack;

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await Shell.Current.GoToAsync("//StatsFriend", new Dictionary<string, object>
        {
            ["userId"] = m.Uid, ["nick"] = m.Nick, ["back"] = "//Spolu"   // Spolu si hospodu pamatuje
        });
        card.GestureRecognizers.Add(tap);
        return card;
    }

    private List<DrinkingFriend> Uncheered() => mates.Where(m => m.SessionId is string s && !Cheers.Reacted(s)).ToList();

    private void UpdateCheerButton()
    {
        var n = Uncheered().Count;
        CheerAllButton.IsVisible = mates.Count > 0;
        CheerAllButton.IsEnabled = n > 0;
        CheerAllButton.Text = n == 0 ? "Všem připito ✔" : n == 1 && mates.Count == 1 ? "Připít 🍻" : "Připít všem 🍻";
    }

    private async void OnCheerAllClicked(object? sender, EventArgs e)
    {
        CheerAllButton.IsEnabled = false;
        try
        {
            foreach (var m in Uncheered())
                await Cheers.SendAsync(m.Uid, m.SessionId!, Cheers.Emojis.Contains(m.Emoji) ? m.Emoji : "🍺");   // tím, co pije
        }
        catch (Exception ex)
        {
            await Listek.AlertAsync(this, "Nepovedlo se", Net.IsNetworkError(ex) ? "Bez signálu se připít nedá." : ex.Message);
        }
        UpdateCheerButton();
    }

    private static T? Res<T>(string key) where T : class =>
        Application.Current?.Resources.TryGetValue(key, out var v) == true ? v as T : null;

    private void OnZpetClicked(object sender, EventArgs e) => OnBackButtonPressed();

    protected override bool OnBackButtonPressed()
    {
        if (Listek.DismissActive()) return true;
        Dispatcher.Dispatch(async () => await Shell.Current.GoToAsync(back));
        return true;
    }
}
