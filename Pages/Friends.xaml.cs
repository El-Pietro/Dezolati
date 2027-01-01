using Dezolati.Controls;
using Dezolati.Models;
using Dezolati.Services;

namespace Dezolati.Pages;

public partial class Friends : ContentPage
{
    private readonly FirestoreService firestoreService = new();

    public Friends()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        Cheers.Received += OnCheerReceived;
        AkceText(AkceService.Mine);
        _ = AkceService.LoadMineAsync().ContinueWith(t => { if (t.IsCompletedSuccessfully) MainThread.BeginInvokeOnMainThread(() => AkceText(t.Result)); });
        await LoadFriendsAndRequests();
    }

    /// <summary>„Akce u kámošů (1 čeká)“ – pozvánka bez odpovědi.</summary>
    private void AkceText(List<AkceInfo> mine)
    {
        var waiting = mine.Count(a => !a.Over && a.MyStatus is null or "wait");
        var running = mine.Any(a => a.Going && a.Running);
        AkceButton.Text = running ? "Akce právě běží 🎉" : waiting > 0 ? $"Akce u kámošů ({waiting} čeká) 🎉" : "Akce u kámošů (beta) 🎉";
        AkceButton.Variant = running || waiting > 0 ? PencilVariant.Primary : PencilVariant.Secondary;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        Cheers.Received -= OnCheerReceived;
    }

    // ---------------- kdo mi připil ----------------

    private readonly List<CheerInfo> myCheers = new();
    private string? mySession;

    /// <summary>Připití z oznámení → hned nahoru (bez čtení).</summary>
    private void OnCheerReceived(CheerInfo cheer, string sessionId) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (mySession != null && mySession != sessionId) myCheers.Clear();   // nové sezení
        mySession = sessionId;
        myCheers.RemoveAll(c => c.FromUid == cheer.FromUid);
        myCheers.Add(cheer);
        RenderCheers();
    });

    private bool cheersOpen;

    /// <summary>
    /// „🍻 Připili si s tebou: Bílas 🍺, Mates 🥃“ – víc než dva se sbalí na jeden řádek („Bílas, Mates a další 3“),
    /// ťuk rozbalí. Ťuk na jméno otevře jeho statistiky.
    /// </summary>
    private void RenderCheers()
    {
        CheersBox.Clear();
        CheersBox.IsVisible = myCheers.Count > 0;
        if (myCheers.Count == 0) return;
        CheersBox.Add(new Label { Text = "🍻 Připili si s tebou: ", Style = AppStyle("Small") });
        var collapsed = !cheersOpen && myCheers.Count > 2;
        var shown = collapsed ? myCheers.Take(2).ToList() : myCheers;
        for (var i = 0; i < shown.Count; i++)
        {
            var c = shown[i];
            var label = new Label
            {
                Text = collapsed ? $"{c.FromNick}{(i < shown.Count - 1 ? ", " : "")}"
                                 : $"{c.FromNick} {c.Emoji}{(i < shown.Count - 1 ? ", " : "")}",
                Style = AppStyle("Small"), TextDecorations = TextDecorations.Underline
            };
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) =>
            {
                if (friends.All(f => f.UserId != c.FromUid)) return;   // jen kámoši
                await Shell.Current.GoToAsync("//StatsFriend", new Dictionary<string, object>
                {
                    ["userId"] = c.FromUid, ["nick"] = c.FromNick, ["back"] = "//Friends"
                });
            };
            label.GestureRecognizers.Add(tap);
            CheersBox.Add(label);
        }
        if (collapsed)
        {
            var more = new Label { Text = $" a další {myCheers.Count - 2}", Style = AppStyle("Small"), TextDecorations = TextDecorations.Underline };
            var open = new TapGestureRecognizer();
            open.Tapped += (_, _) => { cheersOpen = true; RenderCheers(); };
            more.GestureRecognizers.Add(open);
            CheersBox.Add(more);
        }
    }

    private List<UserModel> friends = new();

    private HashSet<string> pendingUids = new();

    private async Task LoadFriendsAndRequests()
    {
        var userId = AuthSession.Uid;
        if (userId == null)
        {
            await Shell.Current.GoToAsync("//SignIn");
            return;
        }

        try
        {
            // jeden dotaz na žádosti i přátele
            var (requests, outgoing, list) = await firestoreService.GetFriendsOverviewAll(userId);
            PendingRequestsList.ItemsSource = requests;
            PendingHeader.IsVisible = PendingRequestsList.IsVisible = requests.Count > 0;
            RenderOutgoing(outgoing);
            pendingUids = requests.Select(r => r.UserId).Concat(outgoing.Select(o => o.UserId)).ToHashSet();
            friends = list;
            FriendBadge.Set(requests.Count);   // odznak na lístku bez dalšího čtení
            _ = RefreshInvitesAsync();
            FriendsNow.RememberFriends(friends);
            RenderFriends(new());               // hned seznam, kdo pije se doplní
            // můj řádek v adresáři (přezdívka + kámoši) – zapíše se jen, když se něco změnilo
            _ = NickDirectory.PublishFriendsAsync(UserSession.Profile?.Nickname, friends);
            if (SuggestStack.IsVisible) _ = LoadSuggestionsAsync();
            _ = LoadNowAsync();
            _ = LoadBestAsync();
            _ = LoadSuchyAsync();
            _ = LoadZabavyAsync();
        }
        catch (Exception ex)
        {
            await Listek.AlertAsync(this, "Chyba", $"Nepodařilo se načíst přátele: {ex.Message}");
        }
    }

    // ---------------- nejlepší přátelé (společné večery) ----------------

    private Dictionary<string, TogetherInfo> together = new();

    private List<UserModel> BestOrder() => friends.Where(f => together.ContainsKey(f.UserId))
        .OrderByDescending(f => together[f.UserId].Count).ThenBy(f => f.Display, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>„🏆 Nejvíc piješ s: Denda 14 · Figo 9 · Bílas 6“</summary>
    private async Task LoadBestAsync()
    {
        try { together = await Together.GetAsync(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Společné večery: {ex.Message}"); return; }
        var top = BestOrder().Take(3).ToList();
        BestLabel.IsVisible = top.Count > 0;
        if (top.Count == 0) return;
        var t = new FormattedString();
        t.Spans.Add(InkSpan("🏆 Nejvíc piješ s: ", "FontSmall", "InkSoft"));
        for (var i = 0; i < top.Count; i++)
        {
            t.Spans.Add(InkSpan(top[i].Display, "FontSmall", "Ink"));
            t.Spans.Add(InkSpan($" {together[top[i].UserId].Count}{(i < top.Count - 1 ? " · " : "")}", "FontSmall", "InkSoft"));
        }
        BestLabel.FormattedText = t;
    }

    // ---------------- zábavy kapel v okolí ----------------

    private async Task LoadZabavyAsync()
    {
        List<(Zabava Z, double? Km)> near;
        try { near = Zabavy.Near(await Zabavy.GetAsync(), 14, 35); }
        catch { return; }
        ZabavyBox.Clear();
        ZabavyBox.IsVisible = near.Count > 0;
        if (near.Count == 0) return;
        var head = new Label { Text = "🎸 Zábavy v okolí ", Style = AppStyle("Small"), TextDecorations = TextDecorations.Underline };
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            var all = Zabavy.Near(await Zabavy.GetAsync(), 60, 60);
            await Listek.AlertAsync(this, "🎸 Zábavy v okolí",
                (all.Count == 0 ? "Nic." : string.Join("\n", all.Select(x => Zabavy.Line(x.Z, x.Km)))) +
                "\n\n(termíny z webů kapel – Arcus, Prorock, Akcent, Sprint, Emergency, Tandem; * = přečteno z obrázku, může být nepřesné)", "Jdu tam");
        };
        head.GestureRecognizers.Add(tap);
        ZabavyBox.Add(head);
        foreach (var (z, km) in near.Take(4))
            ZabavyBox.Add(new Label { Text = Zabavy.Line(z, km), Style = AppStyle("Small") });
        if (near.Count > 4)
            ZabavyBox.Add(new Label { Text = $"a další {near.Count - 4} (ťukni na nadpis)", Style = AppStyle("Small"), TextColor = AppColor("InkSoft") });
    }

    // ---------------- Suchý únor ----------------

    private List<SuchyEntry> suchy = new();

    private async Task LoadSuchyAsync()
    {
        if (SuchyUnor.ActiveYear is not int year) { SuchyBox.IsVisible = false; return; }
        try { suchy = await SuchyUnor.GetAsync(year); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Suchý únor: {ex.Message}"); return; }
        RenderSuchy(year);
    }

    private void RenderSuchy(int year)
    {
        SuchyBox.Clear();
        SuchyBox.IsVisible = true;
        var me = AuthSession.Uid;
        var mine = friends.Select(f => f.UserId).Append(me).ToHashSet();
        var names = friends.ToDictionary(f => f.UserId, f => f.Display);
        var joined = suchy.Any(e => e.Uid == me);

        var head = new Label { Text = $"🏜️ Suchý únor {year} ", Style = AppStyle("Small"), TextDecorations = suchy.Count > 0 ? TextDecorations.Underline : TextDecorations.None };
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await ShowSuchyAllAsync(year);
        head.GestureRecognizers.Add(tap);
        SuchyBox.Add(head);

        if (!SuchyUnor.Started(year))
            SuchyBox.Add(new Label { Text = "Od 1. 2. kdo si cokoli zapíše, vypadne – a kámoši se to dozví.", Style = AppStyle("Small"), TextColor = AppColor("InkSoft") });

        foreach (var e in SuchyUnor.Ranked(suchy.Where(x => mine.Contains(x.Uid)), year).Take(6))
        {
            var name = e.Uid == me ? "Ty" : names.GetValueOrDefault(e.Uid, e.Nick);
            SuchyBox.Add(new Label { Text = $"{name} – {SuchyUnor.Status(e, year)}", Style = AppStyle("Small") });
        }
        var others = suchy.Count(x => !mine.Contains(x.Uid));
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
        var me = AuthSession.Uid;
        var names = friends.ToDictionary(f => f.UserId, f => f.Display);
        var ranked = SuchyUnor.Ranked(suchy, year);
        var holding = ranked.Count(e => e.OutDay == null);
        var text = string.Join("\n", ranked.Select((e, i) =>
            $"{i + 1}. {(e.Uid == me ? "Ty" : names.GetValueOrDefault(e.Uid, e.Nick))} – {SuchyUnor.Status(e, year)}"));
        await Listek.AlertAsync(this, $"Suchý únor {year}",
            $"Drží {holding} z {suchy.Count}.\n\n{text}", "Na zdraví! (vodou)");
    }

    private async void OnBestTapped(object? sender, TappedEventArgs e)
    {
        var list = BestOrder();
        if (list.Count == 0) return;
        var text = string.Join("\n", list.Select((f, i) => $"{Together.Medal(i)}{f.Display} – {Together.Evenings(together[f.UserId].Count)}"));
        await Listek.AlertAsync(this, "S kým nejvíc piješ",
            text + "\n\n(společný večer = ten den jste oba pili ve stejné hospodě nebo kousek od sebe)", "Na zdraví!");
    }

    // ---------------- kdo teď pije + připíjení ----------------

    private async Task LoadNowAsync()
    {
        try
        {
            var all = await FriendsNow.GetAsync(includeMe: true, force: true);
            var me = all.FirstOrDefault(f => f.Uid == AuthSession.Uid);
            RenderFriends(all.Where(f => f.Uid != AuthSession.Uid).ToList());

            // kdo mi připil na moje sezení (sezení končí 3h pauzou → pak už tu nic není)
            myCheers.Clear();
            mySession = me?.SessionId;
            if (me?.SessionId is string session)
                myCheers.AddRange(await Cheers.ForMeAsync(session));
            RenderCheers();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Teď pijí: {ex.Message}");
        }
    }

    /// <summary>Jeden seznam: kdo pije nahoře („🍺 Jméno (hospoda, 20 min)“ + reakce), pak ostatní.</summary>
    private void RenderFriends(List<DrinkingFriend> drinking)
    {
        // smazat staré řádky, prázdný popisek nechat
        foreach (var child in FriendsStack.Children.Where(c => c != EmptyLabel).ToList())
            FriendsStack.Remove(child);
        EmptyLabel.IsVisible = friends.Count == 0;

        var byUid = drinking.GroupBy(f => f.Uid).ToDictionary(g => g.Key, g => g.First());
        uncheered = byUid.Values.Where(d => d.SessionId is string s && !Cheers.Reacted(s)).ToList();
        CheerAllButton.IsVisible = uncheered.Count >= 2;
        // seskupit: hospody (moje první), doma / jinde, pije a nehlásí kde, pak kdo teď nepije
        var myPub = PubMates.MyPub();
        DrinkingFriend D(UserModel f) => byUid[f.UserId];
        var drinkingFriends = friends.Where(f => byUid.ContainsKey(f.UserId)).OrderByDescending(f => D(f).LastDrinkAt).ToList();
        var pubs = drinkingFriends.Where(f => D(f).PubId != null).GroupBy(f => D(f).PubId!)
            .OrderBy(g => g.Key == myPub?.Id ? 0 : 1).ThenByDescending(g => g.Count()).ThenByDescending(g => D(g.First()).LastDrinkAt);
        foreach (var g in pubs)
        {
            var total = AddPubHeader(g.Key, D(g.First()).PubName ?? "Hospoda", g.Key == myPub?.Id);
            _ = FillTotalAsync(total, g.Key);
            foreach (var f in g) AddFriendRow(f, D(f), FriendsNow.Ago(D(f).LastDrinkAt));
        }
        var elsewhere = drinkingFriends.Where(f => D(f).PubId == null && D(f).PubName != null).ToList();
        if (elsewhere.Count > 0)
        {
            AddGroupHeader("🏠 Doma a jinde", null);
            foreach (var f in elsewhere) AddFriendRow(f, D(f), $"{D(f).PubName} · {FriendsNow.Ago(D(f).LastDrinkAt)}");
        }
        var hidden = drinkingFriends.Where(f => D(f).PubName == null).ToList();
        if (hidden.Count > 0)
        {
            AddGroupHeader("🍻 Pije, nehlásí kde", null);
            foreach (var f in hidden) AddFriendRow(f, D(f), FriendsNow.Ago(D(f).LastDrinkAt));
        }
        var rest = friends.Where(f => !byUid.ContainsKey(f.UserId)).OrderBy(f => f.Display, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (rest.Count > 0 && drinkingFriends.Count > 0) AddGroupHeader("Teď nepijí", null, soft: true);
        foreach (var f in rest) AddFriendRow(f, null, null);
    }

    /// <summary>Název hospody (ťuk = kdo tam sedí, jako hospoda na lístku) a pod ním součet, kolik se tam dnes vypilo.</summary>
    private Label AddPubHeader(string pubId, string name, bool withMe)
    {
        var text = new FormattedString();
        var nameSpan = InkSpan(name, "FontLabel", "Pencil");
        nameSpan.TextDecorations = TextDecorations.Underline;
        text.Spans.Add(nameSpan);
        if (withMe) text.Spans.Add(InkSpan("  (i ty)", "FontSmall", "InkSoft"));
        var head = new Label { Style = AppStyle("FieldLabel"), FormattedText = text, Margin = new Thickness(0, FriendsStack.Count > 1 ? 10 : 0, 0, 0) };
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await Shell.Current.GoToAsync("//Spolu", new Dictionary<string, object>
        {
            ["pubId"] = pubId, ["pubName"] = name, ["back"] = "//Friends"
        });
        head.GestureRecognizers.Add(tap);
        FriendsStack.Add(head);

        var total = new Label { Style = AppStyle("Small"), IsVisible = false, Margin = new Thickness(0, -2, 0, 2) };
        if (Application.Current?.Resources.TryGetValue("InkSoft", out var c) == true && c is Color color) total.TextColor = color;
        FriendsStack.Add(total);
        return total;
    }

    private static async Task FillTotalAsync(Label label, string pubId)
    {
        string? text;
        try { text = await PubMates.TotalAsync(pubId); }
        catch { return; }
        MainThread.BeginInvokeOnMainThread(() =>
        {
            label.Text = text ?? "";
            label.IsVisible = text != null;
        });
    }

    private void AddGroupHeader(string title, string? note, bool soft = false)
    {
        var text = new FormattedString();
        text.Spans.Add(InkSpan(title, "FontLabel", soft ? "InkSoft" : "Pencil"));
        if (note != null) text.Spans.Add(InkSpan("  " + note, "FontSmall", "InkSoft"));
        FriendsStack.Add(new Label { Style = AppStyle("FieldLabel"), FormattedText = text, Margin = new Thickness(0, FriendsStack.Count > 1 ? 10 : 0, 0, 0) });
    }

    /// <summary>Řádek kámoše: „🍺 Jméno (před 20 min)“ + reakce na běžící sezení; ťuk na jméno = statistiky.</summary>
    private void AddFriendRow(UserModel friend, DrinkingFriend? now, string? suffix)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection(new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)),
            ColumnSpacing = 6,
            MinimumHeightRequest = 44
        };

        // jméno velké, pod ním malým „před 20 min“ / „doma · před 20 min“ (jméno se tak neusekává)
        var name = new VerticalStackLayout { Spacing = 0, VerticalOptions = LayoutOptions.Center };
        name.Add(new Label
        {
            Text = now != null ? $"{now.Emoji} {friend.Display}" : friend.Display,
            Style = AppStyle("Heading"), HorizontalOptions = LayoutOptions.Fill, HorizontalTextAlignment = TextAlignment.Start,
            LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1
        });
        if (now != null && suffix != null)
        {
            var sub = new Label { Text = suffix, Style = AppStyle("Small"), Margin = new Thickness(0, -6, 0, 2) };
            if (Application.Current?.Resources.TryGetValue("InkSoft", out var c) == true && c is Color color) sub.TextColor = color;
            name.Add(sub);
        }

        var tap = new TapGestureRecognizer();
        var f = friend;
        tap.Tapped += async (_, _) => await Shell.Current.GoToAsync("//StatsFriend", new Dictionary<string, object>
        {
            ["userId"] = f.UserId, ["nick"] = f.Display, ["ownNick"] = f.OwnNickname ?? "", ["back"] = "//Friends"
        });
        name.GestureRecognizers.Add(tap);
        row.Add(name, 0, 0);

        // reakce: jen na běžící sezení (nová verze serveru + appky) a jen jednou
        if (now?.SessionId is string session)
        {
            if (!Cheers.Reacted(session))
            {
                var buttons = new HorizontalStackLayout { Spacing = 3, VerticalOptions = LayoutOptions.Center };
                foreach (var emoji in Cheers.Emojis)
                {
                    var b = new PencilButton
                    {
                        Text = emoji, Variant = PencilVariant.Secondary, WidthRequest = 44,
                        HeightRequest = 38, FontSize = 17
                    };
                    var e = emoji;
                    b.Clicked += async (_, _) => await CheerAsync(now, session, e, buttons);
                    buttons.Add(b);
                }
                row.Add(buttons, 1, 0);
            }
            else
            {
                row.Add(new Label { Text = "připito ✔", Style = AppStyle("Small"), VerticalOptions = LayoutOptions.Center }, 1, 0);
            }
        }

        FriendsStack.Add(row);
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
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Pozvánky: {ex.Message}");
        }
    }

    private async void OnInvitesClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//Pozvanky");

    private async void OnAkceClicked(object? sender, EventArgs e) =>
        await Shell.Current.GoToAsync("//Akce");

    private List<DrinkingFriend> uncheered = new();

    private async void OnCheerAllClicked(object? sender, EventArgs e)
    {
        CheerAllButton.IsEnabled = false;
        try
        {
            foreach (var d in uncheered.ToList())
                await Cheers.SendAsync(d.Uid, d.SessionId!, Cheers.Emojis.Contains(d.Emoji) ? d.Emoji : "🍺");   // tím, co pije
            CheerAllButton.IsVisible = false;
            _ = LoadNowAsync();   // překreslit řádky na „připito ✔“
        }
        catch (Exception ex)
        {
            await Listek.AlertAsync(this, "Nepovedlo se", Net.IsNetworkError(ex) ? "Bez signálu se připít nedá." : ex.Message);
        }
        finally
        {
            CheerAllButton.IsEnabled = true;
        }
    }

    private async Task CheerAsync(DrinkingFriend friend, string session, string emoji, View buttons)
    {
        buttons.IsEnabled = false;
        try
        {
            var sent = await Cheers.SendAsync(friend.Uid, session, emoji);
            if (buttons.Parent is Grid g)
            {
                g.Remove(buttons);
                g.Add(new Label { Text = sent ? $"připito {emoji}" : "připito ✔", Style = AppStyle("Small"),
                                  VerticalOptions = LayoutOptions.Center }, 1, 0);
            }
        }
        catch (Exception ex)
        {
            buttons.IsEnabled = true;
            await Listek.AlertAsync(this, "Nepovedlo se", Net.IsNetworkError(ex) ? "Bez signálu se připít nedá." : ex.Message);
        }
    }

    private static Span InkSpan(string text, string sizeKey, string colorKey)
    {
        var span = new Span { Text = text, FontFamily = "Caveat" };
        span.SetDynamicResource(Span.FontSizeProperty, sizeKey);
        if (Application.Current?.Resources.TryGetValue(colorKey, out var c) == true && c is Color color)
            span.TextColor = color;
        return span;
    }

    private static Style? AppStyle(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var s) == true ? s as Style : null;

    private static Color? AppColor(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var c) == true ? c as Color : null;

    // ---------------- Možná znáš ----------------

    private void OnSuggestTapped(object? sender, TappedEventArgs e)
    {
        SuggestStack.IsVisible = !SuggestStack.IsVisible;
        SuggestToggle.Text = SuggestStack.IsVisible ? "(schovat)" : "(ukázat)";
        if (SuggestStack.IsVisible) _ = LoadSuggestionsAsync();
    }

    private async Task LoadSuggestionsAsync()
    {
        SuggestStack.Clear();
        SuggestStack.Add(new Label { Text = "Hledám…", Style = AppStyle("Small") });
        var dir = await NickDirectory.GetAsync();
        var list = NickDirectory.Suggest(dir, friends.Select(f => f.UserId), exclude: pendingUids);
        SuggestStack.Clear();
        if (list.Count == 0)
        {
            SuggestStack.Add(new Label
            {
                Text = dir.Count == 0 && !Net.IsOnline ? "Bez signálu nic nevymyslím." : "Všechny už máš. Nebo tu kromě vás nikdo nepije.",
                Style = AppStyle("Small")
            });
            return;
        }
        foreach (var s in list)
        {
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection(new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)),
                ColumnSpacing = 6
            };
            var text = new FormattedString();
            text.Spans.Add(InkSpan(s.Nick, "FontLabel", "Ink"));
            if (s.Mutual > 0)
                text.Spans.Add(InkSpan($"  ({Cz.Plural(s.Mutual, "společný", "společní", "společných")})", "FontSmall", "InkSoft"));
            row.Add(new Label { FormattedText = text, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 }, 0, 0);
            var add = new PencilButton
            {
                Text = "Přidat", Variant = PencilVariant.Secondary, WidthRequest = 96, HeightRequest = 38, FontSize = 17
            };
            var suggestion = s;
            add.Clicked += async (_, _) =>
            {
                add.IsEnabled = false;
                if (await RequestAsync(new UserModel { Id = suggestion.Uid, UserId = suggestion.Uid, Nickname = suggestion.Nick }))
                    add.Text = "Posláno";
                else
                    add.IsEnabled = true;
            };
            row.Add(add, 1, 0);
            SuggestStack.Add(row);
        }
    }

    // ---------------- hledání přezdívky (v telefonu) ----------------

    private Dictionary<string, DirectoryEntry>? directory;

    private async void OnNickFocused(object? sender, FocusEventArgs e)
    {
        directory = await NickDirectory.GetAsync();   // 1 čtení max. 3× denně, jinak z telefonu
        RenderSearch();
    }

    private void OnNickTextChanged(object? sender, TextChangedEventArgs e) => RenderSearch();

    private void RenderSearch()
    {
        SearchList.Clear();
        var text = NicknameEntry.Text ?? "";
        var found = directory == null ? new List<DirectoryEntry>() : NickDirectory.Search(directory, text, 4);
        var friendIds = friends.Select(f => f.UserId).ToHashSet();
        found = found.Where(f => !friendIds.Contains(f.Uid)
                                 && !string.Equals(f.Nick, text.Trim(), StringComparison.Ordinal)).ToList();
        SearchList.IsVisible = found.Count > 0;
        foreach (var f in found)
        {
            var label = new Label { Text = f.Nick, Style = AppStyle("Body"), Padding = new Thickness(6, 4) };
            var tap = new TapGestureRecognizer();
            var nick = f.Nick;
            tap.Tapped += (_, _) =>
            {
                NicknameEntry.Text = nick;   // pak „Poslat žádost“
                SearchList.Clear();
                SearchList.IsVisible = false;
            };
            label.GestureRecognizers.Add(tap);
            SearchList.Add(label);
        }
    }

    /// <summary>Poslat žádost; true = odesláno.</summary>
    private async Task<bool> RequestAsync(UserModel target)
    {
        if (AuthSession.Uid is not string userId) return false;
        try
        {
            var problem = await firestoreService.SendFriendRequest(userId, target);
            if (problem != null)
            {
                await Listek.AlertAsync(this, "Hmm", problem);
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            await Listek.AlertAsync(this, "Chyba", Net.IsNetworkError(ex) ? "Bez signálu to nepůjde." : ex.Message);
            return false;
        }
    }

    private async void OnAddFriendClicked(object sender, EventArgs e)
    {
        var nickname = NicknameEntry.Text?.Trim();
        var userId = AuthSession.Uid;

        if (string.IsNullOrEmpty(nickname) || userId == null)
        {
            await Listek.AlertAsync(this, "Chyba", "Zadej přezdívku.");
            return;
        }

        try
        {
            AddButton.IsEnabled = false;

            // z adresáře v telefonu (bez čtení), jinak přesná shoda na serveru (starší verze appky v adresáři nejsou)
            var hit = directory?.Values.FirstOrDefault(d => string.Equals(d.Nick, nickname, StringComparison.CurrentCultureIgnoreCase));
            var friend = hit != null
                ? new UserModel { Id = hit.Uid, UserId = hit.Uid, Nickname = hit.Nick }
                : await firestoreService.FindUserByNickname(nickname);
            if (friend == null)
            {
                await Listek.AlertAsync(this, "Nic", $"Žádný dezolát „{nickname}“ tu není.");
                return;
            }

            var problem = await firestoreService.SendFriendRequest(userId, friend);
            if (problem != null)
            {
                await Listek.AlertAsync(this, "Hmm", problem);
                return;
            }

            NicknameEntry.Text = "";
            SearchList.Clear();
            SearchList.IsVisible = false;
            await Listek.AlertAsync(this, "Hotovo", "Žádost odeslána.");
        }
        catch (Exception ex)
        {
            await Listek.AlertAsync(this, "Chyba", ex.Message);
        }
        finally
        {
            AddButton.IsEnabled = true;
        }
    }

    private async void OnAcceptRequestClicked(object sender, EventArgs e) =>
        await AnswerRequest(sender, "Accepted");

    // ---------------- moje odeslané žádosti ----------------

    private void RenderOutgoing(List<FriendsModel> outgoing)
    {
        OutgoingStack.Clear();
        OutgoingHeader.IsVisible = OutgoingStack.IsVisible = outgoing.Count > 0;
        foreach (var o in outgoing)
        {
            var since = o.CreatedAt is DateTime at ? at.ToLocalTime().ToString("d. M.", System.Globalization.CultureInfo.InvariantCulture) : null;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitionCollection(new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)), ColumnSpacing = 6, Padding = new Thickness(0, 2) };
            var name = new Label
            {
                Text = since == null ? o.Display : $"{o.Display}  (od {since})",
                VerticalOptions = LayoutOptions.Center,
                LineBreakMode = LineBreakMode.TailTruncation
            };
            name.SetDynamicResource(Label.FontSizeProperty, "FontBody");
            var cancel = new PencilButton { Text = "Zrušit", Variant = PencilVariant.Secondary, CommandParameter = o.RequestId };
            cancel.SetDynamicResource(HeightRequestProperty, "ButtonHeightSmall");
            cancel.Clicked += async (_, _) =>
            {
                if (!await Listek.ConfirmAsync(this, "Zrušit žádost?", $"{o.Display} se nic nedozví, žádost prostě zmizí.", "Zrušit žádost", danger: true))
                    return;
                try
                {
                    await firestoreService.UpdateFriendRequest(o.RequestId, "Rejected");   // = smazat
                    await LoadFriendsAndRequests();
                }
                catch (Exception ex)
                {
                    await Listek.AlertAsync(this, "Chyba", ex.Message);
                }
            };
            row.Add(name, 0);
            row.Add(cancel, 1);
            OutgoingStack.Add(row);
        }
    }

    private async void OnRejectRequestClicked(object sender, EventArgs e) =>
        await AnswerRequest(sender, "Rejected");

    private async Task AnswerRequest(object sender, string status)
    {
        if (((PencilButton)sender).CommandParameter is not string requestId || requestId.Length == 0)
            return;

        try
        {
            await firestoreService.UpdateFriendRequest(requestId, status);
            await LoadFriendsAndRequests();
        }
        catch (Exception ex)
        {
            await Listek.AlertAsync(this, "Chyba", ex.Message);
        }
    }

    private void OnZpetClicked(object sender, EventArgs e) => OnBackButtonPressed();

    // systémové tlačítko Zpět: nejdřív zavřít případný lístek s hláškou, pak o stránku zpátky
    protected override bool OnBackButtonPressed()
    {
        if (Listek.DismissActive()) return true;
        Dispatcher.Dispatch(async () => await Shell.Current.GoToAsync("//MainPage"));
        return true;
    }
}
