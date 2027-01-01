using Dezolati.Controls;
using Dezolati.Models;
using Dezolati.Services;
using Mapsui;
using Mapsui.Extensions;
using Mapsui.Layers;
using Mapsui.Nts;
using Mapsui.Projections;
using Mapsui.Styles;
using Mapsui.Tiling;
using Mapsui.Tiling.Layers;
using BruTile;
using BruTile.Predefined;
using BruTile.Web;
using BruTile.Wmsc;
using Mapsui.UI.Maui;
using MBrush = Mapsui.Styles.Brush;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;
using NtsCoordinate = NetTopologySuite.Geometries.Coordinate;
using NetTopologySuite.Operation.Buffer;
using MColor = Mapsui.Styles.Color;
using MFont = Mapsui.Styles.Font;

namespace Dezolati.Pages;

/// <summary>
/// Mapa hospod (Mapsui + dlaždice OpenStreetMap). Hospody jsou z katalogu v telefonu,
/// takže mapa samotná nestojí žádné čtení z Firestore.
/// </summary>
public partial class Hospody : ContentPage, IQueryAttributable
{
    // rozlišení mapy v metrech na pixel (≈ zoom 13 / 16 / 17)
    private const double ResolutionOverview = 19;
    private const double ResolutionStreet = 2.4;
    private const double LabelsBelowResolution = 3.5;

    private static readonly IStyle PubSymbol = new SymbolStyle
    {
        SymbolType = SymbolType.Ellipse,
        SymbolScale = 0.5,
        Fill = new MBrush(new MColor(194, 122, 18)),
        Outline = new Pen(new MColor(59, 35, 20), 2)
    };

    // restaurace tlumeněji, ať hospody vyčnívají
    private static readonly IStyle RestaurantSymbol = new SymbolStyle
    {
        SymbolType = SymbolType.Ellipse,
        SymbolScale = 0.4,
        Fill = new MBrush(new MColor(222, 196, 150)),
        Outline = new Pen(new MColor(107, 90, 58), 2)
    };

    // zavřené podniky šedě a menší
    private static readonly IStyle ClosedSymbol = new SymbolStyle
    {
        SymbolType = SymbolType.Ellipse,
        SymbolScale = 0.35,
        Fill = new MBrush(new MColor(170, 170, 170)),
        Outline = new Pen(new MColor(110, 110, 110), 2)
    };

    // podniky přidané uživateli: hospodská barva, ale hranatě
    private static readonly IStyle CustomSymbol = new SymbolStyle
    {
        SymbolType = SymbolType.Rectangle,
        SymbolScale = 0.45,
        Fill = new MBrush(new MColor(194, 122, 18)),
        Outline = new Pen(new MColor(59, 35, 20), 2)
    };

    private static readonly IStyle PubLabel = new LabelStyle
    {
        LabelColumn = "name",
        MaxVisible = LabelsBelowResolution,           // popisky až při přiblížení
        ForeColor = new MColor(30, 30, 42),
        BackColor = new MBrush(new MColor(245, 245, 220, 220)),
        Font = new MFont { Size = 12 },
        Offset = new Offset(0, -16)
    };

    private static readonly IStyle MeSymbol = new SymbolStyle
    {
        SymbolType = SymbolType.Ellipse,
        SymbolScale = 0.6,
        Fill = new MBrush(new MColor(40, 110, 220)),
        Outline = new Pen(MColor.White, 3)
    };

    // oblíbené: zlaté a větší
    private static readonly IStyle FavoriteSymbol = new SymbolStyle
    {
        SymbolType = SymbolType.Ellipse,
        SymbolScale = 0.65,
        Fill = new MBrush(new MColor(232, 176, 32)),
        Outline = new Pen(new MColor(120, 70, 10), 3)
    };

    // kámoši, kteří tam teď pijí: popisek nad hospodou
    private static readonly IStyle FriendsLabel = new LabelStyle
    {
        LabelColumn = "friends",
        ForeColor = MColor.White,
        BackColor = new MBrush(new MColor(70, 110, 170, 235)),
        Font = new MFont { Size = 13 },
        Offset = new Offset(0, -34)
    };

    private static readonly IStyle FriendSymbol = new SymbolStyle
    {
        SymbolType = SymbolType.Ellipse,
        SymbolScale = 0.45,
        Fill = new MBrush(new MColor(70, 110, 170)),
        Outline = new Pen(MColor.White, 3)
    };

    // záloha bez katalogu ČR: od jakého přiblížení (m/px) se dotahují čtverce z Overpassu
    private const double DownloadBelowResolution = 60;
    private const int MaxCellsAtOnce = 24;

    // víc bodů ve výřezu → shluky s počtem (tisíce bodů mapu sekají); velikost shluku v px
    private const int ClusterAbove = 250;
    private const double ClusterCellPx = 72;

    private static readonly IStyle ClusterSymbol = new SymbolStyle
    {
        SymbolType = SymbolType.Ellipse,
        SymbolScale = 1.0,
        Fill = new MBrush(new MColor(194, 122, 18, 230)),
        Outline = new Pen(new MColor(59, 35, 20), 2)
    };

    private static readonly IStyle ClusterLabel = new LabelStyle
    {
        LabelColumn = "cluster",
        ForeColor = MColor.White,
        BackColor = new MBrush(MColor.Transparent),
        Halo = null,
        Font = new MFont { Size = 13, Bold = true },
        Offset = new Offset(0, 0)
    };

    // domov (jen v telefonu): modrý trojúhelník
    private static readonly IStyle HomeSymbol = new SymbolStyle
    {
        SymbolType = SymbolType.Triangle,
        SymbolScale = 0.6,
        Fill = new MBrush(new MColor(70, 110, 170)),
        Outline = new Pen(MColor.White, 2)
    };

    private MapControl? mapControl;
    private MemoryLayer? homeLayer;
    private MemoryLayer? friendsLayer;
    private CancellationTokenSource? viewportCts;

    // filtr mapy (pamatuje si volbu)
    private bool onlyFavorites = Preferences.Get("map_only_fav", false);
    private bool showClosed = Preferences.Get("map_show_closed", true);
    private HashSet<string> kinds = new((Preferences.Get("map_kinds", "pub,bar,restaurant,biergarten"))
        .Split(',', StringSplitOptions.RemoveEmptyEntries));
    private MemoryLayer? pubLayer;
    private MemoryLayer? meLayer;
    private PubInfo? selected;
    private bool loaded;
    private string addKind = "pub";

    private bool homeRequested;   // přišlo se z Nastavení → „Nastavit domov“
    private bool picking;         // výběr místa pro jinou stránku (místo akce – Services/MapPick.cs) místo domova

    public Hospody()
    {
        InitializeComponent();
    }

    private bool appeared;        // stránka je vidět (OnAppearing už proběhl)

    // Shell u záložky volá ApplyQueryAttributes a OnAppearing v různém pořadí – napoprvé (stránka
    // se teprve vytváří) klidně až PO OnAppearing. Proto: když už je stránka vidět, otevřít domov hned,
    // jinak si to poznamenat pro OnAppearing. (Dřív se křížek ukázal až napodruhé.)
    /// <summary>Ze statistik kámoše: ukázat hospodu, kde naposledy zapisoval, a jeho samotného.</summary>
    private sealed record MapFocus(double Lat, double Lon, string PubId, string Uid, string Nick, string Place);
    private MapFocus? focus;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        // z detailu eventu: zóny trhů zapnout
        if (query.TryGetValue("trhy", out var tr) && tr as string == "1")
        {
            showTrhy = true;
            Preferences.Set("map_trhy", true);
            ShowTrhy();
        }
        if (query.TryGetValue("focusLat", out var fla) && fla is double flat
            && query.TryGetValue("focusLon", out var flo) && flo is double flon)
        {
            string S(string k) => query.TryGetValue(k, out var v) && v is string s ? s : "";
            focus = new MapFocus(flat, flon, S("focusPub"), S("focusUid"), S("focusNick"), S("focusPlace"));
            query.Clear();
            if (appeared && loaded) Dispatcher.Dispatch(ApplyFocus);
            return;   // jinak se použije po načtení hospod (OnAppearing → LoadPubsAsync)
        }
        // z detailu zábavy: ukázat akci na mapě
        if (query.TryGetValue("zabava", out var zk) && zk is string zkey && zkey.Length > 0)
        {
            focusZabava = zkey;
            query.Clear();
            if (appeared && loaded) Dispatcher.Dispatch(async () => await ApplyZabavaFocusAsync());
            return;
        }
        if (!(query.TryGetValue("mode", out var m) && m as string is "home" or "pick")) return;
        picking = m as string == "pick";
        query.Clear();   // ať se režim domova neotevře znovu při každém návratu na mapu
        if (appeared) Dispatcher.Dispatch(OpenHomeMode);
        else homeRequested = true;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        appeared = false;
        focusFriend = null;   // „naposledy tady“ jen pro tu jednu návštěvu mapy
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        appeared = true;
        if (mapControl == null) CreateMap();
        if (homeRequested)
        {
            homeRequested = false;
            OpenHomeMode();
        }
        if (!loaded) await LoadPubsAsync();
        else
        {
            // návrat z profilu hospody – mohl se změnit název, zavřít nebo smazat
            ShowPubs(await PubCatalog.GetAsync());
            if (focus != null) ApplyFocus();
            else if (focusZabava != null) await ApplyZabavaFocusAsync();
            _ = ShowFriendsAsync();
            _ = ShowZabavyAsync();
            if (selected != null && PubCard.IsVisible)
            {
                if (PubService.Find(selected.Id) == null) HideCard();
                else ShowCard(selected, null);
            }
        }
    }

    // ---------------- letecká mapa ----------------

    private const string UserAgent = "Dezolati/2.2 (cz.elpietro.dezolati)";
    private const string KeyAerial = "map_aerial";
    private static readonly GlobalSphericalMercator CuzkSchema = new("image/png", YAxis.OSM, 0, 20, "ortofoto");
    // ČR (zhruba) ve Spherical Mercator – ortofoto se zapíná, jen když je ČR aspoň kouskem na obrazovce
    private static readonly (double MinX, double MinY, double MaxX, double MaxY) CzBox = MercatorBox(12.09, 48.55, 18.87, 51.06);

    private static (double, double, double, double) MercatorBox(double lon1, double lat1, double lon2, double lat2)
    {
        var (x1, y1) = SphericalMercator.FromLonLat(lon1, lat1);
        var (x2, y2) = SphericalMercator.FromLonLat(lon2, lat2);
        return (x1, y1, x2, y2);
    }
    private TileLayer? osmTiles, esriImagery, cuzkPhoto, esriRoads, esriPlaces;
    private bool aerial;

    private static TileLayer EsriLayer(string service, string name) =>
        new(new HttpTileSource(new GlobalSphericalMercator(),
            $"https://services.arcgisonline.com/ArcGIS/rest/services/{service}/MapServer/tile/{{z}}/{{y}}/{{x}}",
            name: name, userAgent: UserAgent)) { Name = name, Enabled = false };

    private void OnAerialTapped(object? sender, TappedEventArgs e) => ApplyAerial(!aerial);

    private void ApplyAerial(bool on)
    {
        aerial = on;
        Preferences.Set(KeyAerial, on);
        if (osmTiles != null) osmTiles.Enabled = !on;
        if (esriRoads != null) esriRoads.Enabled = on;
        if (esriPlaces != null) esriPlaces.Enabled = on;
        UpdateAerialCoverage();
        AerialLabel.Text = on ? "🗺️ Mapa" : "✈️ Letecká";
        mapControl?.Map.RefreshData();
    }

    /// <summary>
    /// Letecká: Esri World Imagery všude a přes ni průhledné ortofoto ČÚZK (ostřejší, jen ČR – za hranicí prosvitne Esri).
    /// ČÚZK se zapne, jen když je ČR aspoň kouskem na obrazovce.
    /// </summary>
    private void UpdateAerialCoverage()
    {
        if (cuzkPhoto == null || esriImagery == null) return;
        var czVisible = true;
        if (mapControl?.Map.Navigator.Viewport is { } vp)
        {
            var e = vp.ToExtent();
            czVisible = e.MinX <= CzBox.MaxX && e.MaxX >= CzBox.MinX && e.MinY <= CzBox.MaxY && e.MaxY >= CzBox.MinY;
        }
        var cz = aerial && czVisible;
        if (cuzkPhoto.Enabled != cz) cuzkPhoto.Enabled = cz;
        if (esriImagery.Enabled != aerial) esriImagery.Enabled = aerial;
        var text = !aerial ? "© přispěvatelé OpenStreetMap"
            : cz ? "© ČÚZK (CC BY 4.0) · © Esri, Maxar" : "© Esri, Maxar, Earthstar Geographics";
        if (MainThread.IsMainThread) AttributionLabel.Text = text;
        else MainThread.BeginInvokeOnMainThread(() => AttributionLabel.Text = text);
    }

    private void CreateMap()
    {
        var map = new Mapsui.Map();
        osmTiles = OpenStreetMap.CreateTileLayer(UserAgent);
        map.Layers.Add(osmTiles);
        // letecká: Esri World Imagery, přes ni průhledné ortofoto ČÚZK (WMS); navrch popisky silnic a míst (Esri)
        esriImagery = EsriLayer("World_Imagery", "Esri letecká");
        cuzkPhoto = new TileLayer(new HttpTileSource(CuzkSchema,
            new WmscRequest(new Uri("https://ags.cuzk.gov.cz/arcgis1/services/ORTOFOTO/MapServer/WMSServer"), CuzkSchema,
                new[] { "0" }, new[] { "" }, new Dictionary<string, string> { ["TRANSPARENT"] = "true" }, "1.1.1"),
            "ČÚZK ortofoto", userAgent: UserAgent)) { Name = "ČÚZK ortofoto", Enabled = false };
        esriRoads = EsriLayer("Reference/World_Transportation", "Esri silnice");
        esriPlaces = EsriLayer("Reference/World_Boundaries_and_Places", "Esri místa");
        map.Layers.Add(esriImagery);
        map.Layers.Add(cuzkPhoto);
        map.Layers.Add(esriRoads);
        map.Layers.Add(esriPlaces);

        pubLayer = new MemoryLayer("Hospody") { Style = null, IsMapInfoLayer = true };
        meLayer = new MemoryLayer("Já") { Style = null };
        homeLayer = new MemoryLayer("Domov") { Style = null };
        trhyLayer = new MemoryLayer("Trhy") { Style = null, IsMapInfoLayer = true };
        zabavyLayer = new MemoryLayer("Zábavy") { Style = null, IsMapInfoLayer = true };
        map.Layers.Add(trhyLayer);   // pod hospodami
        map.Layers.Add(zabavyLayer); // zábavy kapel (uložené / všechny)
        friendsLayer = new MemoryLayer("Kámoši") { Style = null, IsMapInfoLayer = true };
        map.Layers.Add(homeLayer);
        map.Layers.Add(pubLayer);
        map.Layers.Add(friendsLayer);
        map.Layers.Add(meLayer);
        ShowHome();

        // posun / přiblížení mapy → dotáhnout hospody ve výřezu (s prodlevou, ať se nestahuje při každém pohybu)
        map.Navigator.ViewportChanged += (_, _) => { ScheduleViewportCheck(); UpdateAerialCoverage(); };
        ApplyAerial(Preferences.Get(KeyAerial, false));
        PubCatalog.Changed += () => MainThread.BeginInvokeOnMainThread(async () => await EnsureViewportAsync(CancellationToken.None, showErrors: false));
        Favorites.Changed += () => MainThread.BeginInvokeOnMainThread(async () => ShowPubs(await PubCatalog.GetAsync()));

        // výchozí pohled: kde jsem byl naposledy (bez čekání na GPS a síť), jinak domov, jinak Brno
        var start = LastLocation.Get(TimeSpan.FromDays(60)) ?? HomePlace.Location;
        var (x, y) = SphericalMercator.FromLonLat(start?.Lon ?? 16.6068, start?.Lat ?? 49.1951);
        var startRes = start != null ? ResolutionStreet : ResolutionOverview;
        map.Home = n => n.CenterOnAndZoomTo(new MPoint(x, y), startRes);

        mapControl = new MapControl
        {
            Map = map,
            // sever drží nahoře: otáčet se začne až po 35° kroucení, pod 12° se vrátí zpátky
            UnSnapRotationDegrees = 35,
            ReSnapRotationDegrees = 12
        };
        mapControl.Info += OnMapInfo;
        MapHost.Content = mapControl;

        // event: zóny vánočních trhů jako vrstva mapy (kreslí ji Mapsui samo, posouvá se plynule s mapou)
        ShowTrhy();
        Events.Changed += (_, _) => MainThread.BeginInvokeOnMainThread(() => { UpdateFilterChips(); ShowTrhy(); });
    }

    private async Task LoadPubsAsync(bool force = false)
    {
        // poloha hned, souběžně s hospodami (dřív až po načtení katalogu → na slabém signálu mapa visela na Brně)
        var centered = focus == null && focusZabava == null && !HomeCard.IsVisible ? CenterOnMeAsync(silent: true) : Task.CompletedTask;
        LoadingBox.IsVisible = true;
        LoadingSpinner.IsRunning = true;
        RetryButton.IsVisible = false;
        LoadingLabel.Text = "Načítám hospody…";

        try
        {
            var pubs = await PubCatalog.GetAsync();   // co už je v telefonu
            await PubService.LoadOverlayAsync();       // opravené názvy, zavřené a přidané podniky
            _ = Favorites.CleanupAsync();              // smazané / spojené s OSM z oblíbených pryč (zapíše jen při změně)
            ShowPubs(pubs);
            loaded = true;
            LoadingBox.IsVisible = false;

            if (focus != null) ApplyFocus();             // přišlo se ze statistik kámoše → tam, ne ke mně
            else if (focusZabava != null) await ApplyZabavaFocusAsync();   // z detailu zábavy → na ni
            else if (HomeCard.IsVisible && (picking ? MapPick.Start ?? HomePlace.Location : HomePlace.Location) != null) { }   // domov / výběr místa: zůstat na zadaném bodě
            else
            {
                await centered;
                await CenterOnMeAsync(silent: true, move: false);   // hospody už jsou → nabídnout tu, ve které sedím
            }
            await EnsureViewportAsync(CancellationToken.None, showErrors: !PubCatalog.HasAny);
            _ = ShowFriendsAsync();
            _ = ShowZabavyAsync();
        }
        catch (Exception ex)
        {
            LoadingBox.IsVisible = true;
            LoadingSpinner.IsRunning = false;
            LoadingLabel.Text = ex.Message;
            RetryButton.IsVisible = true;
        }
    }

    // ---------------- dotahování hospod podle výřezu ----------------

    private void ScheduleViewportCheck()
    {
        if (!loaded) return;
        viewportCts?.Cancel();
        var cts = viewportCts = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(400, cts.Token);
                await MainThread.InvokeOnMainThreadAsync(() => EnsureViewportAsync(cts.Token, showErrors: false));
            }
            catch (OperationCanceledException) { }
        });
    }

    /// <summary>Výřez mapy v zeměpisných souřadnicích (jih, západ, sever, východ).</summary>
    private (double S, double W, double N, double E, double Resolution)? ViewportBox()
    {
        if (mapControl == null) return null;
        var vp = mapControl.Map.Navigator.Viewport;
        if (vp.Width <= 0 || vp.Height <= 0) return null;
        var halfW = vp.Width * vp.Resolution / 2;
        var halfH = vp.Height * vp.Resolution / 2;
        var (w, s) = SphericalMercator.ToLonLat(vp.CenterX - halfW, vp.CenterY - halfH);
        var (e, n) = SphericalMercator.ToLonLat(vp.CenterX + halfW, vp.CenterY + halfH);
        return (s, w, n, e, vp.Resolution);
    }

    private bool downloading;

    private async Task EnsureViewportAsync(CancellationToken ct, bool showErrors)
    {
        if (ViewportBox() is not { } box) return;
        ShowPubs(await PubCatalog.GetAsync());   // body / shluky pro aktuální výřez

        // katalog celé ČR v telefonu → nic se nestahuje
        if (PubCatalog.HasNational)
        {
            CellStatusLabel.IsVisible = false;
            return;
        }
        if (PubCatalog.NationalLoading || downloading)
        {
            CellStatusLabel.Text = "Stahuji hospody…";
            CellStatusLabel.IsVisible = true;
            return;
        }

        // záloha: čtverce z Overpassu podle výřezu
        if (box.Resolution > DownloadBelowResolution)
        {
            CellStatusLabel.Text = "Přibliž mapu, ať načtu hospody";
            CellStatusLabel.IsVisible = true;
            return;
        }
        var cells = PubCatalog.CellsIn(box.S, box.W, box.N, box.E);
        var missing = cells.Where(c => !PubCatalog.HasCell(c)).ToList();
        if (missing.Count == 0)
        {
            CellStatusLabel.IsVisible = false;
            return;
        }
        if (cells.Count > MaxCellsAtOnce)
        {
            CellStatusLabel.Text = "Přibliž mapu, ať načtu hospody";
            CellStatusLabel.IsVisible = true;
            return;
        }

        CellStatusLabel.Text = "Stahuji hospody v okolí…";
        CellStatusLabel.IsVisible = true;
        downloading = true;
        try
        {
            // posun mapy rozběhnuté stahování neruší (jinak by se odpověď serveru zahodila a čekalo znovu)
            await PubCatalog.EnsureCellsAsync(missing, CancellationToken.None);
            CellStatusLabel.IsVisible = !PubCatalog.HasNational && missing.Any(c => !PubCatalog.HasCell(c));
            if (CellStatusLabel.IsVisible)
                CellStatusLabel.Text = Net.IsOnline ? "Některé hospody se nepodařilo načíst" : "Bez signálu – hospody načtu později";
        }
        catch (Exception ex)
        {
            CellStatusLabel.Text = Net.IsOnline ? "Hospody se nepodařilo načíst" : "Bez signálu – hospody načtu později";
            if (showErrors) await Listek.AlertAsync(this, "Hospody", ex.Message);
        }
        finally
        {
            downloading = false;
        }
        // mezitím se mapa posunula → dotáhnout i nový výřez
        if (ct.IsCancellationRequested) ScheduleViewportCheck();
    }

    // ---------------- kámoši, kteří teď pijí ----------------

    private readonly List<List<DrinkingFriend>> friendGroups = new();

    /// <summary>Kámoš ze statistik, který teď nepije: ukázat ho aspoň u jeho poslední hospody.</summary>
    private (string Uid, string Nick, double Lat, double Lon)? focusFriend;

    private void ApplyFocus()
    {
        if (focus is not { } f || mapControl == null) return;
        focus = null;
        HideCard();
        FilterCard.IsVisible = false;
        var (x, y) = SphericalMercator.FromLonLat(f.Lon, f.Lat);
        mapControl.Map.Navigator.CenterOnAndZoomTo(new MPoint(x, y), ResolutionStreet);
        var pub = (f.PubId.Length > 0 ? PubService.Find(f.PubId) : null) ?? PubService.Nearest(f.Lat, f.Lon, 40);
        if (pub != null) ShowCard(pub, null);
        focusFriend = f.Uid.Length > 0 ? (f.Uid, f.Nick, f.Lat, f.Lon) : null;
        _ = ShowFriendsAsync();
    }

    private async Task ShowFriendsAsync()
    {
        if (friendsLayer == null) return;
        try
        {
            var drinking = await FriendsNow.GetAsync();
            if (focusFriend is { } ff && drinking.All(d => d.Uid != ff.Uid || !d.HasPubLocation))
                drinking = drinking.Where(d => d.Uid != ff.Uid)
                    .Append(new DrinkingFriend(ff.Uid, $"{ff.Nick} (naposledy)", DateTime.UtcNow, null, ff.Lat, ff.Lon, null, null))
                    .ToList();
            var features = new List<IFeature>();
            friendGroups.Clear();
            foreach (var g in drinking.Where(f => f.HasPubLocation)
                         .GroupBy(f => (Math.Round(f.PubLat!.Value, 4), Math.Round(f.PubLon!.Value, 4))))
            {
                var (x, y) = SphericalMercator.FromLonLat(g.Key.Item2, g.Key.Item1);
                var f = new PointFeature(x, y);
                // bez emoji – písmo popisků v mapě je nemá (čtvereček); modrá = kámoši
                f["friends"] = string.Join(", ", g.Select(d => d.PubName is "doma" or "venku" ? $"{d.Nick} ({d.PubName})" : d.Nick));
                f["friendGroup"] = friendGroups.Count.ToString();
                friendGroups.Add(g.ToList());
                f.Styles.Add(FriendSymbol);
                f.Styles.Add(FriendsLabel);
                features.Add(f);
            }
            friendsLayer.Features = features;
            friendsLayer.DataHasChanged();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Kámoši na mapě: {ex.Message}");
        }
    }

    private bool PassesFilter(PubInfo p, bool favorite)
    {
        if (onlyFavorites && !favorite) return false;
        if (!showClosed && PubService.IsClosed(p)) return false;
        return favorite || kinds.Contains(PubService.Kinds.Contains(p.Kind) ? p.Kind : "pub");
    }

    private IFeature PubFeature(PubInfo p, bool favorite)
    {
        var (x, y) = SphericalMercator.FromLonLat(p.Lon, p.Lat);
        var f = new PointFeature(x, y);
        f["id"] = p.Id;
        var closed = PubService.IsClosed(p);
        // bez „★“ – písmo popisků v mapě ho nemá (ukáže čtvereček); oblíbenou pozná podle zlaté tečky
        f["name"] = closed ? PubService.NameOf(p) + " (zavřeno)" : PubService.NameOf(p);
        f.Styles.Add(closed ? ClosedSymbol
            : favorite ? FavoriteSymbol
            : PubService.IsCustom(p) ? CustomSymbol
            : p.Kind == "restaurant" ? RestaurantSymbol
            : PubSymbol);
        f.Styles.Add(PubLabel);
        return f;
    }

    /// <summary>
    /// Hospody ve výřezu (+ půl výřezu okolo na posun). Když je jich moc, sloučí se do shluků s počtem;
    /// oblíbené jsou vždy samostatně (i mimo stažené).
    /// </summary>
    private void ShowPubs(IReadOnlyList<PubInfo> pubs)
    {
        if (pubLayer == null) return;

        var shown = new HashSet<string>();
        var favorites = new List<IFeature>();
        foreach (var (id, fav) in Favorites.All)
        {
            var p = PubService.Find(id) ?? Favorites.ToPub(id, fav);
            if (shown.Add(p.Id) && PassesFilter(p, true)) favorites.Add(PubFeature(p, true));
        }

        var features = new List<IFeature>();
        if (ViewportBox() is { } box)
        {
            var mLat = (box.N - box.S) / 2;
            var mLon = (box.E - box.W) / 2;
            var visible = new List<PubInfo>();
            foreach (var p in PubService.AllPubs(pubs))
            {
                if (p.Lat < box.S - mLat || p.Lat > box.N + mLat || p.Lon < box.W - mLon || p.Lon > box.E + mLon) continue;
                if (!shown.Add(p.Id) || !PassesFilter(p, false)) continue;
                visible.Add(p);
            }

            if (visible.Count <= ClusterAbove)
            {
                foreach (var p in visible) features.Add(PubFeature(p, false));
            }
            else
            {
                var size = ClusterCellPx * box.Resolution;
                var buckets = new Dictionary<(long, long), List<(PubInfo P, double X, double Y)>>();
                foreach (var p in visible)
                {
                    var (x, y) = SphericalMercator.FromLonLat(p.Lon, p.Lat);
                    var key = ((long)Math.Floor(x / size), (long)Math.Floor(y / size));
                    if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new();
                    list.Add((p, x, y));
                }
                foreach (var b in buckets.Values)
                {
                    if (b.Count == 1)
                    {
                        features.Add(PubFeature(b[0].P, false));
                        continue;
                    }
                    var f = new PointFeature(b.Average(i => i.X), b.Average(i => i.Y));
                    f["cluster"] = b.Count.ToString();
                    f.Styles.Add(ClusterSymbol);
                    f.Styles.Add(ClusterLabel);
                    features.Add(f);
                }
            }
        }
        features.AddRange(favorites);   // oblíbené navrch

        pubLayer.Features = features;
        pubLayer.DataHasChanged();
    }

    private void ShowHome()
    {
        if (homeLayer == null) return;
        var features = new List<IFeature>();
        if (HomePlace.Location is { } h)
        {
            var (x, y) = SphericalMercator.FromLonLat(h.Lon, h.Lat);
            var f = new PointFeature(x, y);
            f.Styles.Add(HomeSymbol);
            features.Add(f);
        }
        homeLayer.Features = features;
        homeLayer.DataHasChanged();
    }

    private void OpenHomeMode()
    {
        HideCard();
        FilterCard.IsVisible = false;
        if (AddCard.IsVisible) CloseAdd();
        Crosshair.IsVisible = true;
        HomeCard.IsVisible = true;
        AddButton.IsVisible = false;
        HomeHint.Text = picking ? MapPick.Hint : "Posuň mapu, ať je křížek na tvém domově";
        HomeOkButton.Text = picking ? MapPick.Ok : "Tady bydlím";

        // začít na stávajícím domově (u výběru místa na zadaném bodě), ať se dá jen doladit
        var start = picking ? MapPick.Start ?? HomePlace.Location : HomePlace.Location;
        if (start is { } h && mapControl != null)
        {
            var (x, y) = SphericalMercator.FromLonLat(h.Lon, h.Lat);
            mapControl.Map.Navigator.CenterOnAndZoomTo(new MPoint(x, y), ResolutionStreet);
        }
    }

    private void CloseHomeMode()
    {
        HomeCard.IsVisible = false;
        Crosshair.IsVisible = false;
        AddButton.IsVisible = true;
    }

    private async void OnHomeCancelClicked(object sender, EventArgs e)
    {
        CloseHomeMode();
        await LeaveHomeMode(picked: false);
    }

    /// <summary>Konec režimu domova / výběru místa: zpátky do Nastavení, nebo na stránku, která o místo žádala.</summary>
    private async Task LeaveHomeMode(bool picked)
    {
        if (picking)
        {
            picking = false;
            await Shell.Current.GoToAsync(MapPick.Back, new Dictionary<string, object> { ["picked"] = picked ? "1" : "0" });
        }
        else await Shell.Current.GoToAsync("//Settings");
    }

    private async void OnHomeHereClicked(object sender, EventArgs e)
    {
        if (mapControl == null) return;
        var vp = mapControl.Map.Navigator.Viewport;
        var (lon, lat) = SphericalMercator.ToLonLat(vp.CenterX, vp.CenterY);

        if (picking)
        {
            MapPick.Result = (Math.Round(lat, 6), Math.Round(lon, 6));
            CloseHomeMode();
            await LeaveHomeMode(picked: true);
            return;
        }

        var replace = HomePlace.IsSet;
        if (!await Listek.ConfirmAsync(this, replace ? "Přestěhoval ses?" : "Tady bydlíš?",
                "Pití do 80 m odsud se bude počítat jako „doma“. Poloha domova zůstane jen v tomhle telefonu, " +
                "kámoši uvidí nanejvýš to, že jsi pil doma.",
                replace ? "Nový domov" : "Tady bydlím"))
            return;

        HomePlace.Set(Math.Round(lat, 6), Math.Round(lon, 6));
        CloseHomeMode();
        ShowHome();
        await Shell.Current.GoToAsync("//Settings");
    }

    private void OnMapInfo(object? sender, MapInfoEventArgs e)
    {
        // shluk → přiblížit na něj
        if (e.MapInfo?.Feature is PointFeature { } cluster && cluster["cluster"] != null && mapControl != null)
        {
            var nav = mapControl.Map.Navigator;
            MainThread.BeginInvokeOnMainThread(() =>
                nav.CenterOnAndZoomTo(cluster.Point, nav.Viewport.Resolution / 3, 400));
            return;
        }
        if (AddCard.IsVisible || HomeCard.IsVisible) return;   // při přidávání / domově se ťuká jen na mapu
        // kámoši → jejich kartička
        if (e.MapInfo?.Feature?["friendGroup"] is string gi && int.TryParse(gi, out var groupIndex)
            && groupIndex < friendGroups.Count)
        {
            var group = friendGroups[groupIndex];
            MainThread.BeginInvokeOnMainThread(async () => await ShowFriendCardAsync(group));
            return;
        }
        if (e.MapInfo?.Feature?["zabava"] is string zabKey)
        {
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                if (await Zabavy.FindAsync(zabKey) is { } zab)
                    await ZabavaDetail.ShowAsync(this, zab, Zabavy.Filter(new() { zab }, 400, 0, new()).FirstOrDefault().Km, fromMap: true);
                await ShowZabavyAsync();   // uložení / odebrání se hned projeví
            });
            return;
        }
        if (e.MapInfo?.Feature?["trh"] is string trhId && Trhy.All.FirstOrDefault(z => z.Id == trhId) is { } trh)
        {
            MainThread.BeginInvokeOnMainThread(async () => await ShowTrhAsync(trh));
            return;
        }
        if (e.MapInfo?.Feature?["id"] is not string id) return;
        var pub = PubService.Find(id)
                  ?? (Favorites.All.TryGetValue(id, out var fav) ? Favorites.ToPub(id, fav) : null);
        if (pub == null) return;
        MainThread.BeginInvokeOnMainThread(() => ShowCard(pub, null));
    }

    /// <summary>Kámoši na jednom místě: kde, před kolika minutami, kolik má dnes a promile. Čtení = 1 za kámoše.</summary>
    private async Task ShowFriendCardAsync(List<DrinkingFriend> group)
    {
        HideCard();
        FilterCard.IsVisible = false;
        FriendCardList.Clear();
        var todays = new List<Label>();
        foreach (var f in group)
        {
            var box = new VerticalStackLayout { Spacing = 0 };
            var name = new Label
            {
                Text = $"{f.Emoji} {f.Nick}", Style = AppStyle("Heading"),
                HorizontalOptions = LayoutOptions.Start, HorizontalTextAlignment = TextAlignment.Start
            };
            var tap = new TapGestureRecognizer();
            var friend = f;
            tap.Tapped += async (_, _) => await Shell.Current.GoToAsync("//StatsFriend", new Dictionary<string, object>
            {
                ["userId"] = friend.Uid, ["nick"] = friend.Nick, ["back"] = "//Hospody"
            });
            name.GestureRecognizers.Add(tap);
            box.Add(name);
            box.Add(new Label { Text = $"{f.PubName ?? "pije"} · {FriendsNow.Ago(f.LastDrinkAt)}", Style = AppStyle("Small") });
            var today = new Label { Text = "dnes: …", Style = AppStyle("Small") };
            box.Add(today);
            todays.Add(today);
            FriendCardList.Add(box);
        }
        FriendCard.IsVisible = true;

        // dnešek každého (1 čtení za kámoše) + promile z profilu (0 čtení)
        var fs = new FirestoreService();
        for (var i = 0; i < group.Count; i++)
        {
            var f = group[i];
            string drunk;
            try
            {
                var day = await fs.GetDailyDrinks(f.Uid, f.PubDayNow);
                drunk = day == null || day.Total <= 0 ? "dnes: nic zapsaného" : "dnes: " + Cz.Souhrn(day.Pivo, day.Vino, day.Panaky, day.Michacky);
            }
            catch
            {
                drunk = "dnes: ?";
            }
            if (f.PromileNow is { } p)
                drunk += $" · ≈ {p.Promile.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("cs-CZ"))} ‰";
            todays[i].Text = drunk;
        }
    }

    private void HideFriendCard() => FriendCard.IsVisible = false;

    // Style je i v Mapsui → plné jméno
    private static Microsoft.Maui.Controls.Style? AppStyle(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var s) == true ? s as Microsoft.Maui.Controls.Style : null;

    private void ShowCard(PubInfo pub, double? distanceMeters)
    {
        HideFriendCard();
        selected = pub;
        CardName.Text = PubService.NameOf(pub) + " ";   // mezera: Caveat na Androidu jinak ořízne konec názvu
        var info = PubService.IsClosed(pub) ? "zavřeno · " + pub.KindText : pub.KindText;
        if (!string.IsNullOrEmpty(pub.Address)) info += " · " + pub.Address;
        if (distanceMeters is double d) info += $" · {Math.Round(d)} m";
        CardInfo.Text = info;
        CardStar.Text = Favorites.Is(pub.Id) ? "★" : "☆";
        FilterCard.IsVisible = false;
        PubCard.IsVisible = true;
    }

    private async void OnStarTapped(object? sender, TappedEventArgs e)
    {
        if (selected == null) return;
        try
        {
            var on = await Favorites.ToggleAsync(selected);
            CardStar.Text = on ? "★" : "☆";
        }
        catch (Exception ex)
        {
            await Listek.AlertAsync(this, "Chyba", Net.IsNetworkError(ex) ? "Bez signálu to nejde uložit." : ex.Message);
        }
    }

    /// <summary>Pozvat vybrané kámoše (stránka Pozvánky: nejdřív nabídne „Přidat se“ ke kámošově pozvánce).</summary>
    private async void OnInviteClicked(object sender, EventArgs e)
    {
        if (selected == null) return;
        Pozvani.DraftPub = selected;
        await Shell.Current.GoToAsync("//Pozvanky");
    }

    // ---------------- filtr ----------------

    private void OnFilterClicked(object sender, EventArgs e)
    {
        if (FilterCard.IsVisible) { FilterCard.IsVisible = false; return; }
        HideCard();
        if (AddCard.IsVisible) CloseAdd();
        UpdateFilterChips();
        FilterCard.IsVisible = true;
    }

    private void UpdateFilterChips()
    {
        void Chip(PencilButton b, bool on)
        {
            b.Variant = on ? PencilVariant.Primary : PencilVariant.Secondary;
            b.Opacity = on ? 1.0 : 0.45;
        }
        Chip(ShowAll, !onlyFavorites);
        FTrhy.IsVisible = Events.Active;
        Chip(FTrhy, showTrhy);
        Chip(FZabavy, showAllZabavy);
        Chip(ShowFav, onlyFavorites);
        Chip(FPub, kinds.Contains("pub"));
        Chip(FBar, kinds.Contains("bar"));
        Chip(FRestaurant, kinds.Contains("restaurant"));
        Chip(FGarden, kinds.Contains("biergarten"));
        Chip(FClosed, showClosed);
        FilterButton.Text = onlyFavorites || !showClosed || kinds.Count < 4 ? "Filtr •" : "Filtr";
    }

    private async void ApplyFilter()
    {
        Preferences.Set("map_only_fav", onlyFavorites);
        Preferences.Set("map_show_closed", showClosed);
        Preferences.Set("map_kinds", string.Join(",", kinds));
        UpdateFilterChips();
        ShowPubs(await PubCatalog.GetAsync());
    }

    private void OnShowModeClicked(object sender, EventArgs e)
    {
        onlyFavorites = ((PencilButton)sender).CommandParameter as string == "fav";
        ApplyFilter();
    }

    private void OnFilterKindClicked(object sender, EventArgs e)
    {
        if (((PencilButton)sender).CommandParameter is not string kind) return;
        if (!kinds.Remove(kind)) kinds.Add(kind);
        ApplyFilter();
    }

    private void OnFilterClosedClicked(object sender, EventArgs e)
    {
        showClosed = !showClosed;
        ApplyFilter();
    }

    private void OnFilterDoneClicked(object sender, EventArgs e) => FilterCard.IsVisible = false;

    // ---------------- zábavy kapel na mapě (Services/Zabavy.cs) ----------------
    // Uložené akce jsou na mapě vždy (fialová tečka, dokud neproběhnou), „Zábavy“ ve filtru = všechny do 60 dní.

    private MemoryLayer? zabavyLayer;
    private bool showAllZabavy = Preferences.Get("map_zabavy", false);
    private string? focusZabava;
    private DateTime zabavaFocusedAt = DateTime.MinValue;

    private void OnFilterZabavyClicked(object sender, EventArgs e)
    {
        showAllZabavy = !showAllZabavy;
        Preferences.Set("map_zabavy", showAllZabavy);
        UpdateFilterChips();
        _ = ShowZabavyAsync();
    }

    private async Task ShowZabavyAsync()
    {
        if (zabavyLayer == null) return;
        try
        {
            var list = await Zabavy.SavedUpcomingAsync();
            if (showAllZabavy)
                list = list.Concat(Zabavy.Filter(await Zabavy.GetAsync(), 60, 0, new()).Select(x => x.Z))
                    .Where(z => z.Lat != null && z.Lon != null).GroupBy(z => z.Key).Select(g => g.First()).ToList();
            if (focusZabava != null && await Zabavy.FindAsync(focusZabava) is { } fz && list.All(z => z.Key != fz.Key)) list.Add(fz);
            var saved = Zabavy.Saved;
            var features = new List<IFeature>();
            foreach (var z in list)
            {
                if (z.Lat is not double la || z.Lon is not double lo) continue;
                var (x, y) = SphericalMercator.FromLonLat(lo, la);
                var f = new PointFeature(x, y);
                var on = saved.Contains(z.Key);
                f.Styles.Add(new SymbolStyle
                {
                    SymbolType = SymbolType.Ellipse, SymbolScale = on ? 0.62 : 0.45,
                    Fill = new MBrush(new MColor(123, 63, 160, on ? 255 : 190)), Outline = new Pen(new MColor(245, 245, 220), 2)
                });
                f.Styles.Add(new LabelStyle
                {
                    Text = $"{z.Where} {z.Day:d. M.}", Offset = new Offset(0, -18), MaxVisible = 40,
                    Font = new MFont { Size = 11 }, ForeColor = new MColor(60, 30, 90), BackColor = new MBrush(new MColor(245, 245, 220, 210)),
                    Halo = new Pen(new MColor(245, 245, 220), 1)
                });
                f["zabava"] = z.Key;
                features.Add(f);
            }
            MainThread.BeginInvokeOnMainThread(() =>
            {
                zabavyLayer.Features = features;
                zabavyLayer.DataHasChanged();
            });
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Zábavy na mapě: {ex.Message}"); }
    }

    private async Task ApplyZabavaFocusAsync()
    {
        if (focusZabava is not string key || mapControl == null) return;
        var z = await Zabavy.FindAsync(key);
        await ShowZabavyAsync();
        focusZabava = null;
        zabavaFocusedAt = DateTime.UtcNow;
        if (z?.Lat is not double la || z.Lon is not double lo) return;
        HideCard();
        FilterCard.IsVisible = false;
        var (x, y) = SphericalMercator.FromLonLat(lo, la);
        mapControl.Map.Navigator.CenterOnAndZoomTo(new MPoint(x, y), ResolutionStreet * 4);
        await ZabavaDetail.ShowAsync(this, z, Zabavy.Filter(new() { z }, 400, 0, new()).FirstOrDefault().Km, fromMap: true);
        await ShowZabavyAsync();
    }

    // ---------------- event: vánoční trhy na mapě ----------------

    private bool showTrhy = Preferences.Get("map_trhy", true);
    private bool TrhyOn => showTrhy && Events.Active;

    private void OnFilterTrhyClicked(object sender, EventArgs e)
    {
        showTrhy = !showTrhy;
        Preferences.Set("map_trhy", showTrhy);
        UpdateFilterChips();
        ShowTrhy();
    }

    private static string TrhColor(TrhZone z) => z.Status switch
    {
        "potvrzeno" => "#2E6B3A",
        "nahlaseno" => "#3C6E9E",
        _ => "#C46A12"
    };

    private MemoryLayer? trhyLayer;
    private readonly Dictionary<string, NtsGeometry> trhGeometry = new();   // obrys zóny se počítá jen jednou

    /// <summary>
    /// Zóny trhů jako vrstva Mapsui: obrys (polygony + pásy podél ulic + kruh sloučené do jednoho tvaru),
    /// při oddálení jen tečka. Mapsui ji kreslí samo, takže se nic nepřepočítává při každém posunu mapy.
    /// </summary>
    private void ShowTrhy()
    {
        if (trhyLayer == null) return;
        var features = new List<IFeature>();
        if (TrhyOn)
            foreach (var z in Trhy.All)
            {
                var (r, g, b) = Rgb(TrhColor(z));
                var color = new MColor(r, g, b, 255);
                var key = $"{z.Id}|{z.P?.Count}|{z.L?.Count}|{z.W}|{z.C}|{z.R}";
                if (!trhGeometry.TryGetValue(key, out var geom)) trhGeometry[key] = geom = ZoneGeometry(z);
                var area = new GeometryFeature(geom);
                area.Styles.Add(new VectorStyle
                {
                    Fill = new MBrush(new MColor(r, g, b, 72)), Outline = new Pen(color, 2), MaxVisible = 12
                });
                area["trh"] = z.Id;
                features.Add(area);

                var c = Trhy.CenterOf(z);
                var (cx, cy) = SphericalMercator.FromLonLat(c.Lon, c.Lat);
                var dot = new PointFeature(cx, cy);
                dot.Styles.Add(new SymbolStyle
                {
                    SymbolType = SymbolType.Ellipse, SymbolScale = 0.45, MinVisible = 12,
                    Fill = new MBrush(color), Outline = new Pen(new MColor(245, 245, 220), 2)
                });
                dot["trh"] = z.Id;
                features.Add(dot);
            }
        trhyLayer.Features = features;
        trhyLayer.DataHasChanged();
    }

    private static (int R, int G, int B) Rgb(string hex) =>
        (Convert.ToInt32(hex.Substring(1, 2), 16), Convert.ToInt32(hex.Substring(3, 2), 16), Convert.ToInt32(hex.Substring(5, 2), 16));

    /// <summary>Tvar zóny v souřadnicích mapy (Web Mercator: metry × 1/cos(šířka)).</summary>
    private static NtsGeometry ZoneGeometry(TrhZone z)
    {
        var gf = NetTopologySuite.NtsGeometryServices.Instance.CreateGeometryFactory();
        NtsCoordinate C((double Lat, double Lon) p) { var (x, y) = SphericalMercator.FromLonLat(p.Lon, p.Lat); return new NtsCoordinate(x, y); }
        var c0 = Trhy.CenterOf(z);
        var k = 1 / Math.Cos(c0.Lat * Math.PI / 180);
        var parts = new List<NtsGeometry>();
        foreach (var ring in z.Polys)
        {
            var pts = ring.Select(C).ToList();
            if (!pts[0].Equals2D(pts[^1])) pts.Add(pts[0]);
            if (pts.Count >= 4) parts.Add(gf.CreatePolygon(pts.ToArray()).Buffer(0));
        }
        foreach (var line in z.Lines)
        {
            var pts = line.Select(C).ToArray();
            parts.Add(pts.Length == 1 ? gf.CreatePoint(pts[0]).Buffer(z.W * k, 6)
                : gf.CreateLineString(pts).Buffer(z.W * k, new BufferParameters { EndCapStyle = EndCapStyle.Round, QuadrantSegments = 6 }));
        }
        if (z.Center is { } cc) parts.Add(gf.CreatePoint(C(cc)).Buffer(z.R * k, 8));
        if (parts.Count == 0) return gf.CreatePoint(C(c0));
        var geom = parts[0];
        for (var i = 1; i < parts.Count; i++)
        {
            try { geom = geom.Union(parts[i]); } catch { geom = gf.CreateGeometryCollection(new[] { geom, parts[i] }); }
        }
        return geom;
    }

    private async Task ShowTrhAsync(TrhZone z)
    {
        var state = z.Status switch { "potvrzeno" => "termín potvrzený", "nahlaseno" => "nahlášené od lidí", _ => "termín odhadnutý" };
        var running = z.RunsOn(Events.Today) ? "Dnes běží. " : "";
        var r = await Listek.ShowAsync(this, z.Name + " ", $"{z.When} · {state}\n{running}Zápis tady se počítá do Trhovce a Svařáku. ",
            ("OK", PencilVariant.Primary), ("Tady jsou trhy!", PencilVariant.Secondary));
        if (r == "Tady jsou trhy!") await Shell.Current.GoToAsync("//Trhy");
    }

    /// <summary>Najde polohu, vycentruje mapu a nabídne nejbližší hospodu.</summary>
    private async Task CenterOnMeAsync(bool silent, bool move = true)
    {
        // přišlo se ukázat zábavu → poloha (GPS doběhne později) mapu nepřesune ke mně
        if (silent && (focusZabava != null || DateTime.UtcNow - zabavaFocusedAt < TimeSpan.FromSeconds(60))) move = false;
        try
        {
            var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
            if (status != PermissionStatus.Granted)
            {
                if (silent && status == PermissionStatus.Denied && DeviceInfo.Platform == DevicePlatform.iOS) return;
                status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
            }
            if (status != PermissionStatus.Granted)
            {
                if (!silent)
                    await Listek.AlertAsync(this, "Bez polohy", "Bez povolení polohy nevím, ve které hospodě sedíš.");
                return;
            }

            var loc = await Geolocation.GetLastKnownLocationAsync();
            if (loc == null || DateTimeOffset.Now - loc.Timestamp > TimeSpan.FromMinutes(5))
                loc = await Geolocation.GetLocationAsync(
                    new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(10))) ?? loc;
            if (loc == null)
            {
                if (!silent) await Listek.AlertAsync(this, "Nevím", "Polohu se nepodařilo zjistit.");
                return;
            }

            LastLocation.Remember(loc.Latitude, loc.Longitude, loc.Accuracy);
            var (x, y) = SphericalMercator.FromLonLat(loc.Longitude, loc.Latitude);
            if (meLayer != null)
            {
                var me = new PointFeature(x, y);
                me.Styles.Add(MeSymbol);
                meLayer.Features = new List<IFeature> { me };
                meLayer.DataHasChanged();
            }
            if (move) mapControl?.Map.Navigator.CenterOnAndZoomTo(new MPoint(x, y), ResolutionStreet);

            // sedíš v hospodě? (do 60 m)
            var near = AddCard.IsVisible || HomeCard.IsVisible ? null : PubService.Nearest(loc.Latitude, loc.Longitude, 60);
            if (near != null)
                ShowCard(near, PubCatalog.DistanceMeters(loc.Latitude, loc.Longitude, near.Lat, near.Lon));
        }
        catch (Exception ex)
        {
            if (!silent) await Listek.AlertAsync(this, "Chyba", $"Poloha: {ex.Message}");
        }
    }

    private void HideCard()
    {
        PubCard.IsVisible = false;
        FriendCard.IsVisible = false;
        selected = null;
    }

    // ---------------- přidání podniku ----------------

    private void OnAddClicked(object sender, EventArgs e)
    {
        if (!loaded) return;
        HideCard();
        FilterCard.IsVisible = false;
        AddNameEntry.Text = "";
        SetKind("pub");
        Crosshair.IsVisible = true;
        AddCard.IsVisible = true;
        AddButton.IsVisible = false;
    }

    private void CloseAdd()
    {
        AddCard.IsVisible = false;
        Crosshair.IsVisible = false;
        AddButton.IsVisible = true;
        AddNameEntry.Unfocus();
    }

    private void OnAddCancelClicked(object sender, EventArgs e) => CloseAdd();

    private void OnKindClicked(object sender, EventArgs e) =>
        SetKind(((PencilButton)sender).CommandParameter as string ?? "pub");

    private void SetKind(string kind)
    {
        addKind = kind;
        foreach (var chip in new[] { KindPub, KindBar, KindRestaurant, KindGarden })
        {
            var on = chip.CommandParameter as string == kind;
            chip.Variant = on ? PencilVariant.Primary : PencilVariant.Secondary;
            chip.Opacity = on ? 1.0 : 0.45;
        }
    }

    private static readonly string[] HomeWords =
        { "doma", "domov", "domu", "u me", "u mne", "byt", "chata", "chalupa", "barak", "dum", "home", "u nas", "kvartyr" };

    /// <summary>Název podniku, který je spíš domov („Doma“, „U mě“, „Barák“…). Bez háčků a velkých písmen.</summary>
    private static bool LooksLikeHome(string name)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var ch in name.Normalize(System.Text.NormalizationForm.FormD))
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(ch));
        var n = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @"[^a-z0-9 ]", " ").Trim();
        n = System.Text.RegularExpressions.Regex.Replace(n, @"\s+", " ");
        // jen celé názvy – „Chata pod Sněžkou“ nebo „Dům piva“ jsou podniky
        return HomeWords.Any(w => n == w || n == "moje " + w || n == "muj " + w || n == "nase " + w || n == "u mne " + w);
    }

    private async void OnAddSaveClicked(object sender, EventArgs e)
    {
        if (mapControl == null) return;
        var name = AddNameEntry.Text?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            await Listek.AlertAsync(this, "Jak se jmenuje?", "Napiš název podniku.");
            return;
        }

        var vp = mapControl.Map.Navigator.Viewport;
        var (lon, lat) = SphericalMercator.ToLonLat(vp.CenterX, vp.CenterY);

        // „Doma“, „Domov“, „U mě“… → nejspíš domov, ne hospoda (domov je jen v telefonu, nikam se neposílá)
        if (LooksLikeHome(name))
        {
            var answer = await Listek.ShowAsync(this, "Nemyslíš svůj domov?",
                $"„{name}“ zní jako tvůj domov. Domov se uloží jen v tomhle telefonu – pití tady se pak počítá jako „doma“ a ostatní ho na mapě neuvidí jako hospodu.",
                ("Je to domov", PencilVariant.Primary), ("Ne, je to podnik", PencilVariant.Secondary));
            if (answer == null) return;
            if (answer == "Je to domov")
            {
                HomePlace.Set(Math.Round(lat, 6), Math.Round(lon, 6));
                CloseAdd();
                ShowHome();
                await Listek.AlertAsync(this, "Domov uložen", "Pití do 80 m odsud se počítá jako „doma“. Změnit ho jde v Nastavení.");
                return;
            }
        }

        // nepřidávat podruhé, co už v mapě je
        var near = PubService.Nearest(lat, lon, 25);
        if (near != null && !await Listek.ConfirmAsync(this, "Už tu něco je",
                $"Do 25 m je „{PubService.NameOf(near)}“. Opravdu přidat nový podnik?", "Přidat"))
            return;

        try
        {
            AddSaveButton.IsEnabled = false;
            var pub = await PubService.CreateAsync(name, addKind, lat, lon);
            _ = OsmReports.SubmitAsync(pub, "added");   // návrh poznámky do OpenStreetMap (schvaluje správce)
            CloseAdd();
            ShowPubs(await PubCatalog.GetAsync());
            ShowCard(pub, null);
        }
        catch (Exception ex)
        {
            await Listek.AlertAsync(this, "Chyba", $"Podnik se nepodařilo přidat: {ex.Message}");
        }
        finally
        {
            AddSaveButton.IsEnabled = true;
        }
    }

    private async void OnWhereAmIClicked(object sender, EventArgs e) => await CenterOnMeAsync(silent: false);

    private async void OnRetryClicked(object sender, EventArgs e) => await LoadPubsAsync(force: true);

    private async void OnOpenClicked(object sender, EventArgs e)
    {
        if (selected == null) return;
        await Shell.Current.GoToAsync("//Hospoda", new Dictionary<string, object>
        {
            ["pubId"] = selected.Id
        });
    }

    private void OnZpetClicked(object sender, EventArgs e) => OnBackButtonPressed();

    protected override bool OnBackButtonPressed()
    {
        if (Listek.DismissActive()) return true;
        if (FilterCard.IsVisible)
        {
            FilterCard.IsVisible = false;
            return true;
        }
        if (AddCard.IsVisible)
        {
            CloseAdd(); // Zpět při přidávání = zrušit
            return true;
        }
        if (HomeCard.IsVisible)
        {
            CloseHomeMode(); // Zpět při nastavování domova = zpátky do Nastavení (u výběru místa na tu stránku)
            Dispatcher.Dispatch(async () => await LeaveHomeMode(picked: false));
            return true;
        }
        if (FriendCard.IsVisible)
        {
            FriendCard.IsVisible = false;
            return true;
        }
        if (PubCard.IsVisible)
        {
            HideCard(); // nejdřív zavřít kartičku
            return true;
        }
        Dispatcher.Dispatch(async () => await Shell.Current.GoToAsync("//MainPage"));
        return true;
    }
}
