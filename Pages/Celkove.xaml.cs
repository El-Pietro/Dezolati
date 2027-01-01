using Dezolati.Controls;
using Dezolati.Services;

namespace Dezolati.Pages;

/// <summary>Celkové statistiky appky: všichni / jen kámoši, týden / měsíc / celkem. 1 čtení denně (Services/GlobalStats.cs).</summary>
public partial class Celkove : ContentPage
{
    private GlobalData? data;
    private Dictionary<string, string> nicks = new();
    private HashSet<string> circle = new();
    private bool friendsOnly;
    private GlobalStats.Period period = GlobalStats.Period.Month;

    private static readonly string[] WeekShort = { "Po", "Út", "St", "Čt", "Pá", "So", "Ne" };

    public Celkove()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        Busy.IsVisible = Busy.IsRunning = true;
        try
        {
            data = await GlobalStats.GetAsync();
            nicks = await GlobalStats.NicksAsync();
            circle = await GlobalStats.MyCircleAsync();
        }
        catch (Exception ex)
        {
            await Listek.AlertAsync(this, "Celkové statistiky", Net.IsNetworkError(ex) ? "Bez signálu to nepůjde." : ex.Message);
        }
        finally { Busy.IsVisible = Busy.IsRunning = false; }
        Render();
    }

    private void OnCircleClicked(object? sender, EventArgs e)
    {
        friendsOnly = (sender as PencilButton)?.CommandParameter as string == "friends";
        Render();
    }

    private void OnPeriodClicked(object? sender, EventArgs e)
    {
        period = ((sender as PencilButton)?.CommandParameter as string) switch
        {
            "week" => GlobalStats.Period.Week, "all" => GlobalStats.Period.All, _ => GlobalStats.Period.Month
        };
        Render();
    }

    private static void SetChip(PencilButton chip, bool selected)
    {
        chip.Variant = selected ? PencilVariant.Primary : PencilVariant.Secondary;
        chip.Opacity = selected ? 1.0 : 0.45;
    }

    private string Nick(string uid) => uid == AuthSession.Uid ? "Ty" : nicks.GetValueOrDefault(uid, "?");

    private void Render()
    {
        SetChip(AllChip, !friendsOnly);
        SetChip(FriendsChip, friendsOnly);
        SetChip(WeekChip, period == GlobalStats.Period.Week);
        SetChip(MonthChip, period == GlobalStats.Period.Month);
        SetChip(AllTimeChip, period == GlobalStats.Period.All);
        Body.Clear();
        Body2.Clear();
        if (data == null)
        {
            SubLabel.Text = "Statistiky se počítají každé ráno v 7:00 – zatím nic.";
            ChartsBox.IsVisible = false;
            return;
        }
        SubLabel.Text = $"Stav k {GlobalStats.Day(data.Updated)} · {Cz.Plural(data.People, "piják", "pijáci", "pijáků")} v appce";
        var only = friendsOnly ? circle : null;

        // síň slávy
        Heading("🏆 Síň slávy");
        Ranking("Nejvíc kousků", GlobalStats.Kind.Total, only, 10);
        Ranking("🍺 Pivař", GlobalStats.Kind.Pivo, only, 3);
        Ranking("🍷 Vinař", GlobalStats.Kind.Vino, only, 3);
        Ranking("🥃 Panákovač", GlobalStats.Kind.Panaky, only, 3);

        // alkoholik dne: posledních 7 dní (z denních součtů, respektuje filtr)
        Heading("🥴 Alkoholik dne");
        var days = data.Recent.Keys.OrderByDescending(d => d).Take(7).ToList();
        var any = false;
        foreach (var day in days)
        {
            var top = data.Recent[day].Where(kv => only == null || only.Contains(kv.Key))
                .Select(kv => (kv.Key, T: kv.Value.Sum())).OrderByDescending(x => x.T).FirstOrDefault();
            if (top.Key == null || top.T <= 0) continue;
            Row(GlobalStats.Day(day), $"{Nick(top.Key)} – {Cz.Plural(top.T, "kousek", "kousky", "kousků")}", top.Key == AuthSession.Uid);
            any = true;
        }
        if (!any) Small("Zatím nikdo.");

        // kdy se pije (celá appka)
        ChartsBox.IsVisible = true;
        WhenLabel.Text = GlobalStats.WhenText(data);
        var hours = Enumerable.Range(0, 24).Select(h => (h + 12) % 24)   // od poledne do poledne – noc uprostřed
            .Select(h => new[] { data.Hours.GetValueOrDefault($"h{h:00}") }).ToList();
        HoursChart.Drawable = new SketchChart { Values = hours, Seed = 5 };
        HoursChart.Invalidate();
        HoursLabels.Clear();
        var hl = new[] { "12", "18", "0", "6", "11" };
        for (var i = 0; i < hl.Length; i++)
            HoursLabels.Add(new Label { Text = hl[i], Style = AppStyle("Small"), HorizontalOptions = i == 0 ? LayoutOptions.Start : i == hl.Length - 1 ? LayoutOptions.End : LayoutOptions.Center }, i, 0);
        var week = Enumerable.Range(0, 7).Select(i => new[] { data.Weekdays[(i + 1) % 7] }).ToList();   // Po–Ne
        WeekChart.Drawable = new SketchChart { Values = week, Seed = 11 };
        WeekChart.Invalidate();
        WeekLabels.Clear();
        for (var i = 0; i < 7; i++) WeekLabels.Add(new Label { Text = WeekShort[i], Style = AppStyle("Small"), HorizontalOptions = LayoutOptions.Center }, i, 0);

        // série
        Heading("🔥 Nejdelší série", Body2);
        var streaks = data.Users.Values.Where(u => !u.Hide && u.Best > 1 && (only == null || only.Contains(u.Uid)))
            .OrderByDescending(u => u.Best).Take(5).ToList();
        if (streaks.Count == 0) Small("Zatím nikdo nepil dva dny v kuse. Podezřelé.", Body2);
        for (var i = 0; i < streaks.Count; i++)
            Row($"{i + 1}. {Nick(streaks[i].Uid)}", Cz.Plural(streaks[i].Best, "den", "dny", "dní"), streaks[i].Uid == AuthSession.Uid, Body2);

        // hospody appky
        Heading("🍺 Hospody appky", Body2);
        var pubs = data.Pubs.Where(p => p.Name != null).OrderByDescending(p => p.Visits).ThenByDescending(p => p.Count).Take(5).ToList();
        if (pubs.Count == 0) Small("Zatím se neví – hospody se počítají od verze 3.16.", Body2);
        for (var i = 0; i < pubs.Count; i++)
            Row($"{i + 1}. {pubs[i].Name}", $"{Cz.Plural(pubs[i].Visits, "návštěva", "návštěvy", "návštěv")} · {pubs[i].Count}", false, Body2);

        // celá appka
        Heading("📊 Celá appka", Body2);
        Small($"🍺 {Cz.Piva(data.SumP)} · 🍷 {Cz.Plural(data.SumV, "víno", "vína", "vín")} · 🥃 {Cz.Plural(data.SumS, "panák", "panáky", "panáků")}" +
              (data.SumM > 0 ? $" · 🍹 {data.SumM}" : ""), Body2);
        if (data.Record is { } rec)
            Small($"Rekordní den: {GlobalStats.Day(rec.Day)} – {Cz.Plural(rec.Total, "kousek", "kousky", "kousků")} dohromady.", Body2);
    }

    private void Ranking(string title, GlobalStats.Kind kind, ISet<string>? only, int take)
    {
        var list = GlobalStats.Ranking(data!, period, kind, only, take);
        if (list.Count == 0) return;
        Body.Add(new Label { Text = title, Style = AppStyle("FieldLabel"), Margin = new Thickness(0, 6, 0, 0) });
        for (var i = 0; i < list.Count; i++)
            Row($"{Together.Medal(i)}{Nick(list[i].Uid)}", list[i].Value.ToString(), list[i].Uid == AuthSession.Uid);
    }

    private void Heading(string text, VerticalStackLayout? target = null) =>
        (target ?? Body).Add(new Label { Text = text, Style = AppStyle("Heading"), Margin = new Thickness(0, 12, 0, 0) });

    private void Small(string text, VerticalStackLayout? target = null) =>
        (target ?? Body).Add(new Label { Text = text, Style = AppStyle("Small") });

    private void Row(string left, string right, bool me, VerticalStackLayout? target = null)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitionCollection(new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)) };
        var l = new Label { Text = left, Style = AppStyle(me ? "Heading" : "Body") };
        var r = new Label { Text = right, Style = AppStyle("Body"), Padding = new Thickness(3, 0, 12, 0) };
        g.Add(l, 0, 0);
        g.Add(r, 1, 0);
        (target ?? Body).Add(g);
    }

    private static Style? AppStyle(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var s) == true ? s as Style : null;

    private void OnZpetClicked(object sender, EventArgs e) => OnBackButtonPressed();

    protected override bool OnBackButtonPressed()
    {
        if (Listek.DismissActive()) return true;
        Dispatcher.Dispatch(async () => await Shell.Current.GoToAsync("//StatsFriend", new Dictionary<string, object>
        {
            ["userId"] = AuthSession.Uid ?? "", ["nick"] = "Moje", ["back"] = "//MainPage"
        }));
        return true;
    }
}
