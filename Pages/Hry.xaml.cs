using Dezolati.Controls;
using Dezolati.Services;

namespace Dezolati.Pages;

/// <summary>Hospodské hry: hráči u stolu, šipky a kostky. Všechno jen v telefonu.</summary>
public partial class Hry : ContentPage
{
    private List<string> players = new();
    private int dartsStart = Preferences.Get("hry_sipky_start", 501);
    // zavření: "double" / "master" / "single" (dřív jen bool hry_sipky_double)
    private string outMode = Preferences.Get("hry_sipky_out", Preferences.Get("hry_sipky_double", true) ? "double" : "single");
    private bool pairs = Preferences.Get("hry_kostky_dvojicky", true);

    public Hry()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        players = GamePlayers.Load();
        if (players.Count == 0)
        {
            await UserSession.EnsureReadyAsync();
            if (UserSession.Profile?.Nickname is string me && me.Length > 0) players.Add(me);
        }
        TargetEntry.Text = Preferences.Get("hry_kostky_cil", 10000).ToString();
        ContinueDarts.IsVisible = DartsGame.LoadSaved(DartsGame.Key) is { Finished: false };
        ContinueDice.IsVisible = DiceGame.LoadSaved(DiceGame.Key) is { Finished: false };
        ContinueDice2.IsVisible = SimpleDiceGame.LoadSaved(SimpleDiceGame.Key) is { Finished: false };
        var pourBest = Preferences.Get("hry_cepovani_best", -1);
        PourBestLabel.Text = $"Tvůj rekord: {pourBest} bodů";
        PourBestLabel.IsVisible = pourBest >= 0;
        var slideBest = Preferences.Get("hry_klouzani_best", -1);
        SlideBestLabel.Text = $"Tvůj rekord: {slideBest} bodů";
        SlideBestLabel.IsVisible = slideBest >= 0;
        var waiterBest = Preferences.Get("hry_cisnik_best", -1);
        WaiterBestLabel.Text = $"Tvůj rekord: {waiterBest} bodů";
        WaiterBestLabel.IsVisible = waiterBest >= 0;
        var glassBest = Preferences.Get("hry_sklo_best", -1);
        GlassBestLabel.Text = $"Tvůj rekord: {glassBest} bodů";
        GlassBestLabel.IsVisible = glassBest >= 0;
        var brewBest = Preferences.Get("hry_varna_best", -1);
        BrewBestLabel.Text = $"Nejlepší várka: {brewBest} bodů";
        BrewBestLabel.IsVisible = brewBest >= 0;
        RenderPlayers();
        UpdateChips();
    }

    // ---------------- hráči ----------------

    // seznam pro přetahování: ObservableCollection = CollectionView umí podržet a přetáhnout (ostatní se rozestoupí)
    private sealed class PlayerRow : System.ComponentModel.INotifyPropertyChanged
    {
        private string title = "";
        public string Name { get; init; } = "";
        public string Title
        {
            get => title;
            set { title = value; PropertyChanged?.Invoke(this, new(nameof(Title))); }
        }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }

    private readonly System.Collections.ObjectModel.ObservableCollection<PlayerRow> rows = new();
    private const double RowHeight = 46;
    private bool listReady;

    private void SetupPlayersList()
    {
        if (listReady) return;
        listReady = true;
        PlayersList.ItemsSource = rows;
        PlayersList.ItemTemplate = new DataTemplate(() =>
        {
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection(new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto)),
                ColumnSpacing = 8, HeightRequest = RowHeight, BackgroundColor = Color.FromArgb("#F5F5DC")
            };
            var name = new Label { Style = AppStyle("Body"), VerticalOptions = LayoutOptions.Center };
            name.SetBinding(Label.TextProperty, nameof(PlayerRow.Title));
            row.Add(name, 0, 0);
            // úchyt – jen nápověda, přetáhnout jde za celý řádek
            var grip = new Label { Text = "⠿", FontSize = 22, VerticalOptions = LayoutOptions.Center };
            if (Application.Current?.Resources.TryGetValue("InkSoft", out var c) == true && c is Color color) grip.TextColor = color;
            row.Add(grip, 1, 0);
            var remove = new PencilButton { Text = "Pryč", Variant = PencilVariant.Secondary, WidthRequest = 84, HeightRequest = 38, FontSize = 16 };
            remove.Clicked += (sender, _) =>
            {
                if ((sender as BindableObject)?.BindingContext is not PlayerRow r) return;
                var i = rows.IndexOf(r);
                if (i < 0) return;
                players.RemoveAt(i);
                SavePlayers();
            };
            row.Add(remove, 2, 0);
            return row;
        });
    }

    private void RenderPlayers()
    {
        SetupPlayersList();
        rows.Clear();
        for (var i = 0; i < players.Count; i++)
            rows.Add(new PlayerRow { Name = players[i], Title = $"{i + 1}. {players[i]}" });
        PlayersList.HeightRequest = Math.Max(1, players.Count * RowHeight);
        PlayersList.IsVisible = players.Count > 0;
        NoPlayersLabel.IsVisible = players.Count == 0;
        ReorderHint.IsVisible = players.Count > 1;
    }

    /// <summary>Puštěno po přetažení: nové pořadí uložit a přečíslovat (seznam se nepřestavuje, ať neblikne).</summary>
    private void OnPlayersReordered(object? sender, EventArgs e)
    {
        players = rows.Select(r => r.Name).ToList();
        GamePlayers.Save(players);
        for (var i = 0; i < rows.Count; i++) rows[i].Title = $"{i + 1}. {rows[i].Name}";
    }

    private void SavePlayers()
    {
        GamePlayers.Save(players);
        RenderPlayers();
    }

    private void OnAddPlayerClicked(object? sender, EventArgs e)
    {
        var name = NewPlayerEntry.Text?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        if (name.Length > 20) name = name[..20];
        players.Add(name);
        NewPlayerEntry.Text = "";
        SavePlayers();
    }

    private void OnShuffleClicked(object sender, EventArgs e)
    {
        players = players.OrderBy(_ => Random.Shared.Next()).ToList();
        SavePlayers();
    }

    // ---------------- volby ----------------

    private void OnStartScoreClicked(object sender, EventArgs e)
    {
        dartsStart = ((PencilButton)sender).CommandParameter as string switch { "301" => 301, "701" => 701, _ => 501 };
        Preferences.Set("hry_sipky_start", dartsStart);
        UpdateChips();
    }

    private void OnDoubleClicked(object sender, EventArgs e)
    {
        outMode = ((PencilButton)sender).CommandParameter as string ?? "double";
        Preferences.Set("hry_sipky_out", outMode);
        UpdateChips();
    }

    private void OnPairsClicked(object sender, EventArgs e)
    {
        pairs = ((PencilButton)sender).CommandParameter as string == "1";
        Preferences.Set("hry_kostky_dvojicky", pairs);
        UpdateChips();
    }

    private void UpdateChips()
    {
        SetChip(Start301, dartsStart == 301);
        SetChip(Start501, dartsStart == 501);
        SetChip(Start701, dartsStart == 701);
        SetChip(DoubleOn, outMode == "double");
        SetChip(MasterOn, outMode == "master");
        SetChip(DoubleOff, outMode == "single");
        SetChip(PairsOn, pairs);
        SetChip(PairsOff, !pairs);
    }

    private static void SetChip(PencilButton chip, bool selected)
    {
        chip.Variant = selected ? PencilVariant.Primary : PencilVariant.Secondary;
        chip.Opacity = selected ? 1.0 : 0.45;
    }

    // ---------------- start ----------------

    private async Task<bool> ReadyAsync(bool running)
    {
        if (players.Count < 1)
        {
            await Listek.AlertAsync(this, "Kdo hraje?", "Přidej aspoň jednoho hráče.");
            return false;
        }
        return !running || await Listek.ConfirmAsync(this, "Nová hra?", "Rozehraná hra se zahodí.", "Nová hra", danger: true);
    }

    private async void OnDartsClicked(object sender, EventArgs e)
    {
        if (!await ReadyAsync(ContinueDarts.IsVisible)) return;
        var game = new DartsGame { Players = players.ToList(), Start = dartsStart, DoubleOut = outMode == "double", MasterOut = outMode == "master" };
        game.Save();
        await Shell.Current.GoToAsync("//Sipky");
    }

    private async void OnDiceClicked(object sender, EventArgs e)
    {
        var target = int.TryParse(TargetEntry.Text?.Trim(), out var t) && t >= 300 ? t : 10000;
        Preferences.Set("hry_kostky_cil", target);
        if (!await ReadyAsync(ContinueDice.IsVisible)) return;
        var game = new DiceGame
        {
            Players = players.ToList(),
            Totals = players.Select(_ => 0).ToList(),
            Target = target,
            Pairs = pairs
        };
        game.Save();
        await Shell.Current.GoToAsync("//Kostky");
    }

    private async void OnQuizClicked(object sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//Kviz");

    private async void OnPourClicked(object sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//Cepovani");

    private async void OnSlideClicked(object sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//Klouzani");

    private async void OnWaiterClicked(object sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//Cisnik");

    private async void OnGlassClicked(object sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//Sklo");

    private async void OnBrewClicked(object sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//Varna");

    private async void OnDice2Clicked(object sender, EventArgs e)
    {
        var target = int.TryParse(TargetEntry.Text?.Trim(), out var t) && t >= 300 ? t : 10000;
        Preferences.Set("hry_kostky_cil", target);
        if (!await ReadyAsync(ContinueDice2.IsVisible)) return;
        var game = new SimpleDiceGame
        {
            Players = players.ToList(),
            Totals = players.Select(_ => 0).ToList(),
            Target = target
        };
        game.Save();
        await Shell.Current.GoToAsync("//Kostky2");
    }

    private async void OnContinueDice2Clicked(object sender, EventArgs e) => await Shell.Current.GoToAsync("//Kostky2");

    private async void OnContinueDartsClicked(object sender, EventArgs e) => await Shell.Current.GoToAsync("//Sipky");

    private async void OnContinueDiceClicked(object sender, EventArgs e) => await Shell.Current.GoToAsync("//Kostky");

    private static Style? AppStyle(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var s) == true ? s as Style : null;

    private void OnZpetClicked(object sender, EventArgs e) => OnBackButtonPressed();

    protected override bool OnBackButtonPressed()
    {
        if (Listek.DismissActive()) return true;
        Dispatcher.Dispatch(async () => await Shell.Current.GoToAsync("//MainPage"));
        return true;
    }
}
