using System.Globalization;
using Dezolati.Controls;
using Dezolati.Services;

namespace Dezolati.Pages;

/// <summary>Šipky 501 / 301: zapisuje se součet tří šipek, appka hlídá přehození a double out.</summary>
public partial class Sipky : ContentPage
{
    private static readonly CultureInfo Cs = new("cs-CZ");
    private DartsGame? game;

    // počítadlo: číslo, které právě píše; v režimu 🧮 šipky z terče (sčítají se)
    private string typed = "";
    private readonly List<DartHit> darts = new();
    private bool calc;
    private readonly SceneDrawable board = new() { Width = DartBoard.Size, Height = DartBoard.Size };

    public Sipky()
    {
        InitializeComponent();
        // klávesnice 1–9, pak ⌫ 0
        var keys = new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "⌫", "0" };
        for (var i = 0; i < keys.Length; i++)
        {
            var k = keys[i];
            var b = new PencilButton { Text = k, Variant = PencilVariant.Secondary, HeightRequest = 52, FontSize = 26 };
            b.Clicked += (_, _) => Key(k);
            KeyGrid.Add(b, i % 3, i / 3);
            keyButtons.Add(b);
        }
        // klávesy se přizpůsobí místu, které na lístku zbyde (bez posouvání)
        KeyGrid.SizeChanged += (_, _) => FitKeys();
        // prázdné řádky (hláška, zavření) nezabírají místo
        InfoLabel.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Label.Text)) InfoLabel.IsVisible = !string.IsNullOrEmpty(InfoLabel.Text); };
        CheckoutLabel.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Label.Text)) CheckoutLabel.IsVisible = !string.IsNullOrEmpty(CheckoutLabel.Text); };
        // terč: čtverec přes šířku lístku, ťuknutí → pole
        board.Scene = () => DartBoard.Build(game is { Finished: false } g ? DartBoard.RouteFields(g.CheckoutHintFor(g.Current)) : null);
        BoardView.Drawable = board;
        var tap = new TapGestureRecognizer();
        tap.Tapped += OnBoardTapped;
        BoardView.GestureRecognizers.Add(tap);
        ShowInput();
    }

    private readonly List<PencilButton> keyButtons = new();
    private double lastKeyH = -1;

    private void FitKeys()
    {
        if (KeyGrid.Height <= 0) return;
        var h = Math.Clamp((KeyGrid.Height - 3 * 6) / 4, 28, 64);
        if (Math.Abs(h - lastKeyH) < 1) return;
        lastKeyH = h;
        foreach (var b in keyButtons)
        {
            b.HeightRequest = h;
            b.FontSize = Math.Clamp(h * 0.48, 18, 26);
        }
    }

    private int Total => calc ? darts.Sum(d => d.Value) : int.TryParse(typed, out var t) ? t : 0;

    private void Key(string k)
    {
        InfoLabel.Text = "";
        if (k == "⌫") { if (typed.Length > 0) typed = typed[..^1]; }
        else if (typed.Length < 3 && typed != "0") typed += k;   // kolo max. 180
        ShowInput();
    }

    /// <summary>Ťuknutí do terče: přepočet na plátno (SceneDrawable ho vycentruje a zvětší) → šipka.</summary>
    private void OnBoardTapped(object? sender, TappedEventArgs e)
    {
        if (e.GetPosition(BoardView) is not Point pt || darts.Count >= 3) return;
        var scale = Math.Min(BoardView.Width / DartBoard.Size, BoardView.Height / DartBoard.Size);
        var x = (pt.X - (BoardView.Width - DartBoard.Size * scale) / 2) / scale;
        var y = (pt.Y - (BoardView.Height - DartBoard.Size * scale) / 2) / scale;
        if (DartBoard.Hit(x, y) is { } hit) AddDart(hit);
    }

    private void OnMissClicked(object? sender, EventArgs e) => AddDart(new DartHit("0", 0));

    private void OnBoardBackClicked(object? sender, EventArgs e)
    {
        if (darts.Count > 0) darts.RemoveAt(darts.Count - 1);
        ShowInput();
    }

    private void AddDart(DartHit hit)
    {
        InfoLabel.Text = "";
        if (darts.Count < 3) darts.Add(hit);
        ShowInput();
    }

    private void ShowInput()
    {
        EntryDisplay.Text = Total.ToString();
        KeyGrid.IsVisible = !calc;
        BoardView.IsVisible = BoardKeys.IsVisible = calc;
        MissButton.IsEnabled = darts.Count < 3;
        ExprLabel.IsVisible = calc;
        ExprLabel.Text = calc ? (darts.Count == 0 ? "ťukni do terče, kam šipky letěly" : string.Join(" + ", darts.Select(d => d.Name)) + " = " + Total) : "";
        BoardView.Invalidate();
        // kolik zbyde, když to zapíše
        if (game is { Finished: false } g && (Total > 0 || typed.Length > 0 || darts.Count > 0))
        {
            var left = g.Remaining(g.Current) - Total;
            TurnLabel.Text = left < 0 || ((g.DoubleOut || g.MasterOut) && left == 1)
                ? $"{g.Players[g.Current]} – to je přes, kolo neplatí"
                : $"{g.Players[g.Current]} – zbyde {left}";
        }
        else if (game is { Finished: false } g2)
            TurnLabel.Text = $"Hází {g2.Players[g2.Current]} – zbývá {g2.Remaining(g2.Current)}";
    }

    private void OnCalcClicked(object? sender, EventArgs e)
    {
        if (calc && darts.Count > 0) typed = darts.Sum(d => d.Value).ToString();   // z terče na klávesnici: součet zůstane
        darts.Clear();
        calc = !calc;
        CalcButton.Variant = calc ? PencilVariant.Primary : PencilVariant.Secondary;
        ShowInput();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        game = DartsGame.LoadSaved(DartsGame.Key);
        InfoLabel.Text = "";
        Render();
    }

    private void Render()
    {
        Board.Clear();
        if (game == null || game.Players.Count == 0)
        {
            TitleLabel.Text = "Šipky";
            TurnLabel.Text = "Žádná hra. Založ ji v Hrách.";
            CheckoutLabel.Text = "";
            InputBox.IsVisible = false;
            UndoButton.IsEnabled = false;
            return;
        }

        TitleLabel.Text = $"Šipky {game.Start}" + game.OutText;
        for (var i = 0; i < game.Players.Count; i++)
        {
            var current = !game.Finished && i == game.Current;
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection(
                    new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(new GridLength(90))),
                ColumnSpacing = 8
            };
            var name = game.Winner == i ? $"{game.Players[i]} – vítěz!" : game.Players[i] + (current ? "  (hází)" : "");
            row.Add(new Label
            {
                Text = name, Style = AppStyle(current || game.Winner == i ? "Heading" : "Body"),
                VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1
            }, 0, 0);
            row.Add(new Label
            {
                Text = game.Remaining(i).ToString(), Style = AppStyle("Heading"),
                VerticalOptions = LayoutOptions.Center, HorizontalTextAlignment = TextAlignment.End
            }, 1, 0);
            row.Add(new Label
            {
                Text = game.VisitsOf(i) > 0 ? $"prům. {game.Average(i).ToString("0", Cs)}" : "",
                Style = AppStyle("Small"), VerticalOptions = LayoutOptions.Center, HorizontalTextAlignment = TextAlignment.End
            }, 2, 0);
            Board.Add(row);
        }

        UndoButton.IsEnabled = game.CanUndo;
        InputBox.IsVisible = !game.Finished;
        if (game.Finished)
        {
            TurnLabel.Text = game.Winner is int w ? $"Vyhrál(a) {game.Players[w]}! 🍻" : "Konec hry";
            CheckoutLabel.Text = "Poražení platí rundu.";
            return;
        }
        var left = game.Remaining(game.Current);
        TurnLabel.Text = $"Hází {game.Players[game.Current]} – zbývá {left}";
        // od 180 dolů: čím zavřít (nebo že to třemi šipkami nejde)
        CheckoutLabel.Text = game.CheckoutHintFor(game.Current) ?? "";
        ShowInput();
    }

    private async void OnSubmitClicked(object? sender, EventArgs e) => await SubmitAsync(Total);

    private async Task SubmitAsync(int points)
    {
        if (game == null || game.Finished) return;
        var who = game.Players[game.Current];
        var result = game.Submit(points);
        if (result == DartsResult.NeedsDouble)
        {
            var closed = await Listek.ConfirmAsync(this, game.CloseQuestion,
                game.MasterOut ? $"{who} je na nule. Poslední šipka šla do dvojitého nebo trojitého pole (nebo bullseye)?"
                               : $"{who} je na nule. Poslední šipka šla do dvojitého pole (nebo bullseye)?", "Ano", "Ne");
            result = game.Submit(points, closed);
        }
        InfoLabel.Text = result switch
        {
            DartsResult.Invalid => $"{points} třemi šipkami hodit nejde.",
            DartsResult.Bust => $"{who} přehodil(a) – kolo neplatí.",
            DartsResult.Win => "",
            _ => $"{who}: {points}"
        };
        if (result != DartsResult.Invalid) { typed = ""; darts.Clear(); }
        Render();
    }

    private void OnUndoClicked(object sender, EventArgs e)
    {
        if (game?.Undo() is { } prev)
        {
            game = prev;
            InfoLabel.Text = "Vráceno.";
            Render();
        }
    }

    private async void OnEndClicked(object sender, EventArgs e)
    {
        if (game != null && !game.Finished &&
            !await Listek.ConfirmAsync(this, "Konec hry?", "Rozehraná hra se zahodí.", "Konec", danger: true))
            return;
        game?.Clear();
        await Shell.Current.GoToAsync("//Hry");
    }

    private static Style? AppStyle(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var s) == true ? s as Style : null;

    private void OnZpetClicked(object sender, EventArgs e) => OnBackButtonPressed();

    // Zpět jen odejde do Her – hra zůstává uložená a jde v ní pokračovat
    protected override bool OnBackButtonPressed()
    {
        if (Listek.DismissActive()) return true;
        Dispatcher.Dispatch(async () => await Shell.Current.GoToAsync("//Hry"));
        return true;
    }
}
