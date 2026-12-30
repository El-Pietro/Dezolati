using Microsoft.Maui.Controls.Shapes;

namespace Dezolati.Controls
{
    /// <summary>
    /// Dialogy ve stylu lístku místo nativních DisplayAlert / DisplayActionSheet.
    /// Lístek se vykreslí přes aktuální stránku (ztmavené pozadí, lehce pootočený papír, pastelková tlačítka).
    /// </summary>
    public static class Listek
    {
        // právě otevřený lístek (systémové tlačítko Zpět ho zavře)
        private static TaskCompletionSource<string?>? _active;

        /// <summary>Zavře otevřený lístek jako ťuknutí mimo. true = nějaký byl otevřený.</summary>
        public static bool DismissActive() => _active?.TrySetResult(null) == true;

        private static readonly Color Paper = Color.FromArgb("#F5F5DC");   // stejná "Beige" jako lístky
        private static readonly Color Ink = Color.FromArgb("#6B3E1E");

        /// <summary>Lístek „pracuju…“ bez tlačítek (stahování apod.). Zavře se přes Dispose.</summary>
        public sealed class BusyNote : IDisposable
        {
            private readonly Label _text;
            private readonly Action _close;
            private bool _closed;

            internal BusyNote(Label text, Action close)
            {
                _text = text;
                _close = close;
            }

            public void SetText(string text) =>
                MainThread.BeginInvokeOnMainThread(() => _text.Text = text);

            public void Dispose()
            {
                if (_closed) return;
                _closed = true;
                MainThread.BeginInvokeOnMainThread(_close);
            }
        }

        public static BusyNote? ShowBusy(Page? page, string title, string text)
        {
            var host = page as ContentPage ?? Shell.Current?.CurrentPage as ContentPage;
            if (host?.Content is not View original) return null;

            var titleLabel = new Label { Text = title, HorizontalOptions = LayoutOptions.Fill, HorizontalTextAlignment = TextAlignment.Center };
            titleLabel.SetDynamicResource(Label.FontSizeProperty, "FontHeading");
            var textLabel = new Label { Text = text, HorizontalOptions = LayoutOptions.Fill, HorizontalTextAlignment = TextAlignment.Center };
            textLabel.SetDynamicResource(Label.FontSizeProperty, "FontBody");

            var card = new Border
            {
                BackgroundColor = Paper,
                Stroke = Ink.WithAlpha(0.35f),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 2 },
                Padding = new Thickness(22, 18),
                Margin = new Thickness(32),
                MaximumWidthRequest = 420,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                Rotation = -1.5,
                Shadow = new Shadow { Brush = Colors.Black, Offset = new Point(4, 6), Radius = 12, Opacity = 0.6f },
                Content = new VerticalStackLayout
                {
                    Spacing = 10,
                    Children = { titleLabel, new ActivityIndicator { IsRunning = true, Color = Ink }, textLabel }
                }
            };

            // ztmavení zároveň blokuje ťukání do stránky pod ním
            var dim = new BoxView { Color = Colors.Black, Opacity = 0.55 };
            dim.GestureRecognizers.Add(new TapGestureRecognizer());

            var root = new Grid();
            host.Content = null;
            root.Add(original);
            root.Add(dim);
            root.Add(card);
            host.Content = root;

            return new BusyNote(textLabel, () =>
            {
                host.Content = null;
                root.Clear();
                host.Content = original;
            });
        }

        /// <summary>Hláška s jedním tlačítkem.</summary>
        public static Task AlertAsync(Page? page, string title, string? message, string ok = "OK") =>
            ShowAsync(page, title, message, (ok, PencilVariant.Primary));

        /// <summary>Ano/ne. danger = potvrzovací tlačítko červenou pastelkou.</summary>
        public static async Task<bool> ConfirmAsync(Page? page, string title, string? message,
            string yes, string no = "Nic", bool danger = false) =>
            await ShowAsync(page, title, message,
                (yes, danger ? PencilVariant.Danger : PencilVariant.Primary),
                (no, PencilVariant.Secondary)) == yes;

        /// <summary>
        /// Obecný dialog. Vrací text zmáčknutého tlačítka, null = ťuknutí mimo lístek.
        /// </summary>
        public static Task<string?> ShowAsync(Page? page, string title, string? message,
            params (string Text, PencilVariant Variant)[] buttons) => ShowCoreAsync(page, title, message, null, buttons);

        /// <summary>Dotaz na text (jméno, název…) na lístku; null = Nic / ťuknutí mimo / prázdné.</summary>
        public static async Task<string?> PromptAsync(Page? page, string title, string? message, string ok,
            string? placeholder = null, int maxLength = 60, string? initial = null)
        {
            var entry = new Entry { Placeholder = placeholder, MaxLength = maxLength, Text = initial ?? "", Margin = new Thickness(0, 0, 0, 4) };
            entry.SetDynamicResource(Entry.FontSizeProperty, "FontBody");
            entry.Completed += (_, _) => { if (_active is { } a) a.TrySetResult(ok); };
            var r = await ShowCoreAsync(page, title, message, entry, (ok, PencilVariant.Primary), ("Nic", PencilVariant.Secondary));
            entry.Unfocus();
            var text = entry.Text?.Trim();
            return r == ok && !string.IsNullOrEmpty(text) ? text : null;
        }

        /// <summary>Dialog s vlastním obsahem (kalendář, hodiny…). Obsah může dialog zavřít přes <see cref="Resolve"/>.</summary>
        public static Task<string?> ShowCustomAsync(Page? page, string title, string? message, View content,
            params (string Text, PencilVariant Variant)[] buttons) => ShowCoreAsync(page, title, message, content, buttons);

        /// <summary>Zavřít otevřený dialog s výsledkem (z vlastního obsahu).</summary>
        public static void Resolve(string? result) => _active?.TrySetResult(result);

        private static async Task<string?> ShowCoreAsync(Page? page, string title, string? message, View? extra,
            params (string Text, PencilVariant Variant)[] buttons)
        {
            var host = page as ContentPage ?? Shell.Current?.CurrentPage as ContentPage;
            if (host?.Content is not View original)
            {
                // nouzovka: nativní dialog
                var p = page ?? Application.Current?.MainPage;
                if (p == null) return null;
                if (buttons.Length <= 1)
                {
                    await p.DisplayAlert(title, message ?? "", buttons.FirstOrDefault().Text ?? "OK");
                    return buttons.FirstOrDefault().Text;
                }
                return await p.DisplayActionSheet(title, null, null, buttons.Select(b => b.Text).ToArray());
            }

            var tcs = new TaskCompletionSource<string?>();
            _active = tcs;
            var content = BuildStack(host, title, message, extra, buttons, t => tcs.TrySetResult(t), out _);
            var ov = Overlay.Open(host, original, content, () => tcs.TrySetResult(null));
            await ov.ShowAsync();
            if (extra is Entry en) en.Focus();

            var result = await tcs.Task;
            if (_active == tcs) _active = null;
            await ov.CloseAsync();
            return result;
        }

        /// <summary>
        /// Několik lístků za sebou (tutoriál): papír i ztmavení zůstanou, při „Další“ se obsah jen prolne
        /// a popis se během vteřiny „dopíše“. Ťuknutí na lístek dopíše hned. Poslední krok má „Jasně“.
        /// </summary>
        public static async Task ShowStepsAsync(Page? page, IReadOnlyList<(string Title, string? Message, View? Extra)> steps)
        {
            var host = page as ContentPage ?? Shell.Current?.CurrentPage as ContentPage;
            if (host?.Content is not View original || steps.Count == 0) return;

            var tcs = new TaskCompletionSource<string?>();
            _active = tcs;
            CancellationTokenSource? typing = null;

            View Build(int i, out Label? msg)
            {
                var buttons = i == steps.Count - 1
                    ? new[] { ("Jasně", PencilVariant.Primary) }
                    : new[] { ("Další", PencilVariant.Primary), ("Přeskočit", PencilVariant.Secondary) };
                return BuildStack(host, steps[i].Title, steps[i].Message, steps[i].Extra, buttons, t => tcs.TrySetResult(t), out msg);
            }

            void StartTyping(Label? msg, string? text)
            {
                typing?.Cancel();
                if (msg == null || string.IsNullOrEmpty(text)) return;
                var cts = typing = new CancellationTokenSource();
                var tap = new TapGestureRecognizer();
                tap.Tapped += (_, _) => cts.Cancel();   // text v posouvací ploše ťuknutí podkladu nepustí
                msg.GestureRecognizers.Add(tap);
                _ = TypeAsync(msg, text, cts.Token);
            }

            var holder = new ContentView { Content = Build(0, out var first) };
            // psát až na ukázaném lístku (popisek bez handleru vykreslil rozepsaný text systémovým písmem)
            if (first != null) first.Opacity = 0;
            var ov = Overlay.Open(host, original, holder, () => tcs.TrySetResult(null));
            ov.PaperTapped = () => typing?.Cancel();
            await ov.ShowAsync();
            if (first != null)
            {
                StartTyping(first, steps[0].Message);
                first.Opacity = 1;
            }

            for (var i = 0; ; )
            {
                var r = await tcs.Task;
                if (r != "Další" || i + 1 >= steps.Count) break;
                i++;
                tcs = new TaskCompletionSource<string?>();
                _active = tcs;
                await holder.FadeTo(0, 120, Easing.CubicIn);
                holder.Content = Build(i, out var msg);
                StartTyping(msg, steps[i].Message);
                await holder.FadeTo(1, 160, Easing.CubicOut);
            }

            typing?.Cancel();
            if (_active == tcs) _active = null;
            await ov.CloseAsync();
        }

        /// <summary>
        /// „Psaní propiskou“: celý text je na místě od začátku (zbytek průhledný), takže nic neposkakuje
        /// ze řádku na řádek; po písmenkách (~10 ms na znak, nejvýš 2 s). Zrušení = hned celý.
        /// </summary>
        private static async Task TypeAsync(Label label, string text, CancellationToken ct)
        {
            var color = label.TextColor ?? Color.FromArgb("#1E1E2A");
            Span Mk(string t, Color c)
            {
                // Span na Androidu nedědí písmo ze stylu labelu → nastavit ručně
                var s = new Span { Text = t, FontFamily = "Caveat", TextColor = c };
                s.SetDynamicResource(Span.FontSizeProperty, "FontBody");
                return s;
            }
            var shown = Mk("", color);
            var hidden = Mk(text, Colors.Transparent);
            var fs = new FormattedString();
            fs.Spans.Add(shown);
            fs.Spans.Add(hidden);
            label.FormattedText = fs;

            var durationMs = Math.Min(2000.0, text.Length * 10.0);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                while (sw.ElapsedMilliseconds < durationMs)
                {
                    await Task.Delay(16, ct);
                    var n = Math.Min(text.Length, (int)(text.Length * sw.ElapsedMilliseconds / durationMs));
                    shown.Text = text[..n];
                    hidden.Text = text[n..];
                }
            }
            catch (TaskCanceledException) { }
            label.FormattedText = null;
            label.Text = text;
        }

        /// <summary>Nadpis, text (dlouhý se posouvá), vlastní obsah a tlačítka pod sebou.</summary>
        private static VerticalStackLayout BuildStack(ContentPage host, string title, string? message, View? extra,
            (string Text, PencilVariant Variant)[] buttons, Action<string> clicked, out Label? messageLabel)
        {
            messageLabel = null;
            var stack = new VerticalStackLayout { Spacing = 10 };
            var titleLabel = new Label
            {
                Text = title,
                HorizontalOptions = LayoutOptions.Fill,
                HorizontalTextAlignment = TextAlignment.Center
            };
            titleLabel.SetDynamicResource(Label.FontSizeProperty, "FontHeading");
            stack.Add(titleLabel);

            if (!string.IsNullOrWhiteSpace(message))
            {
                var label = messageLabel = new Label
                {
                    Text = message,
                    HorizontalOptions = LayoutOptions.Fill,
                    HorizontalTextAlignment = TextAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 6)
                };
                label.SetDynamicResource(Label.FontSizeProperty, "FontBody");

                // dlouhý text (novinky ve verzi…) se posouvá, nadpis a tlačítka zůstanou vidět
                var pageHeight = host.Height > 0
                    ? host.Height
                    : DeviceDisplay.MainDisplayInfo.Height / Math.Max(1, DeviceDisplay.MainDisplayInfo.Density);
                var textMax = Math.Max(120, pageHeight - 64 /* okraj */ - 36 /* padding */ - 60 /* nadpis */ - buttons.Length * 62 - 24);
                // MaximumHeightRequest v StackLayoutu na Androidu nestačí (ScrollView dostane celou výšku textu
                // a není co posouvat) → pevná výška, když se text nevejde. Odhad výšky textu
                // (měřit Label, který ještě nemá handler, na Androidu vrací 0).
                var width = Math.Min(420, (host.Width > 0 ? host.Width : 360) - 64) - 44;
                var font = Application.Current?.Resources.TryGetValue("FontBody", out var fb) == true && fb is double f ? f : 22;
                var perLine = Math.Max(10, width / (font * 0.42));
                var lines = message.Split('\n').Sum(l => Math.Max(1, (int)Math.Ceiling(l.Length / perLine)));
                var needed = lines * font * 1.3 + 6;
                stack.Add(new ScrollView
                {
                    Content = label,
                    HeightRequest = needed > textMax ? textMax : -1,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Default
                });
            }
            if (extra != null) stack.Add(extra);
            foreach (var (text, variant) in buttons)
            {
                var b = new PencilButton { Text = text, Variant = variant };
                b.Clicked += (_, _) => clicked(text);
                stack.Add(b);
            }
            return stack;
        }

        /// <summary>Ztmavený stůl + pootočený papír přes stránku; obsah lístku jde vyměnit bez zavření.</summary>
        private sealed class Overlay
        {
            private BoxView _dim = null!;
            private Border _card = null!;
            private Grid _root = null!;
            private ContentPage _host = null!;
            private View _original = null!;

            /// <summary>Ťuknutí na papír mimo tlačítka (tutoriál: dopsat text hned).</summary>
            public Action? PaperTapped { get; set; }

            public static Overlay Open(ContentPage host, View original, View content, Action outside)
            {
                var ov = new Overlay { _host = host, _original = original };

                // ztmavení stolu
                ov._dim = new BoxView { Color = Colors.Black, Opacity = 0 };
                var dimTap = new TapGestureRecognizer();
                dimTap.Tapped += (_, _) => outside();
                ov._dim.GestureRecognizers.Add(dimTap);

                // ťuknutí na lístek samotný ho nezavře: chytá ho podklad POD obsahem – kdyby to bylo
                // na lístku, Android by posouvání textu sebral. Barva papíru (průhledný Android kreslí šedě).
                var paperTap = new BoxView { Color = Paper };
                var tap = new TapGestureRecognizer();
                tap.Tapped += (_, _) => ov.PaperTapped?.Invoke();
                paperTap.GestureRecognizers.Add(tap);
                var cardContent = new Grid();
                cardContent.Add(paperTap);
                cardContent.Add(content);

                // papír: lehce pootočený, se stínem jako na stole
                ov._card = new Border
                {
                    BackgroundColor = Paper,
                    Stroke = Ink.WithAlpha(0.35f),
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 2 },
                    Padding = new Thickness(22, 18),
                    Margin = new Thickness(32),
                    MaximumWidthRequest = 420,
                    HorizontalOptions = LayoutOptions.Center,
                    VerticalOptions = LayoutOptions.Center,
                    Rotation = -1.5,
                    Opacity = 0,
                    Scale = 0.9,
                    Shadow = new Shadow { Brush = Colors.Black, Offset = new Point(4, 6), Radius = 12, Opacity = 0.6f },
                    Content = cardContent
                };

                var overlay = new Grid();
                overlay.Add(ov._dim);
                overlay.Add(ov._card);

                ov._root = new Grid();
                host.Content = null;          // odpojit původní obsah…
                ov._root.Add(original);       // …a dát ho pod lístek
                ov._root.Add(overlay);
                host.Content = ov._root;
                return ov;
            }

            public Task ShowAsync() => Task.WhenAll(
                _dim.FadeTo(0.55, 140),
                _card.FadeTo(1, 140),
                _card.ScaleTo(1, 160, Easing.CubicOut));

            public async Task CloseAsync()
            {
                await Task.WhenAll(
                    _dim.FadeTo(0, 110),
                    _card.FadeTo(0, 110),
                    _card.ScaleTo(0.94, 110));

                // vrátit stránku do původního stavu
                _host.Content = null;
                _root.Clear();
                _host.Content = _original;
            }
        }
    }
}
