using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace BssOverlay;

/// <summary>Menuen: sidebar til venstre, én side ad gangen til højre.</summary>
public sealed partial class MenuWindow : Window
{
    /// <summary>Altid filens eget nummer, så menuen og opdateringen ikke kan sige noget forskelligt.</summary>
    public static readonly string Version = Updater.Short(typeof(MenuWindow).Assembly.GetName().Version!);

    private const int FirstHotkey = 2, ModNoRepeat = 0x4000, WmHotkey = 0x0312;

    private static readonly Brush
        Card = Theme.Card, Ink = Theme.Ink, Green = Tile.Frozen(0x12, 0x8A, 0x35), Yellow = Tile.Frozen(0xFF, 0xD0, 0x47), Grey = Tile.Frozen(0x6A, 0x77, 0x7F);

    // Ikoner fra Windows' egen symbolskrift (Segoe Fluent Icons / Segoe MDL2 Assets).
    private const string IcoHome = "\uE80F", IcoTiles = "\uE71D", IcoLayout = "\uE740", IcoRate = "\uE71E", IcoVoice = "\uE767", IcoSize = "\uE740",
        IcoEye = "\uE7B3", IcoHide = "\uED1A", IcoPlay = "\uE768", IcoWarn = "\uE7BA", IcoMin = "\uE921", IcoClose = "\uE8BB", IcoProfile = "\uE77B", IcoPrice = "\uE8EC", IcoCalc = "\uE8EF", IcoGear = "\uE713", IcoMute = "\uE74F", IcoBoost = "\uE945", IcoStop = "\uE71A", IcoWax = "\uE9D5", IcoMacro = "\uE7B8", IcoStinger = "\uE916", IcoMove = "\uE7C2", IcoTimer = "\uE823";

    private readonly Settings _settings;
    private readonly Overlay _overlay;
    private readonly BuffReader _reader;
    private readonly ProfileStore _profiles;
    private ContentControl _page = null!;
    private readonly List<RadioButton> _pages = [];

    // Alt herunder laves på ny, når der skiftes profil. Så viser menuen altid den profils tal.
    private System.Windows.Shapes.Ellipse _dot = null!;
    private TextBlock _status = null!, _live = null!, _warnText = null!;
    private Outlined _tileCount = null!;
    private Button _move = null!;
    private WrapPanel _liveBox = null!;
    private readonly Dictionary<string, (UIElement Row, TextBlock Text)> _chips = [];
    private Border _warn = null!;
    private Button _warnMove = null!, _moveLens = null!;
    private BigButton _boost = null!;
    private Outlined _note = null!;
    private readonly CameraTurn _turner = new(Settings.TestMode ? () => false : null);
    private readonly Button[] _turnKeys = new Button[2];
    private TextBlock? _turnText;
    private int _choosing = -1;
    private int _shownPage;
    private string _shownName = "";
    private bool _building, _moving, _unsaved;

    public MenuWindow(Settings settings, Overlay overlay, BuffReader reader, ProfileStore profiles)
    {
        _profiles = profiles; _settings = settings; _overlay = overlay; _reader = reader;
        Title = "Apollo " + Version;
        Width = 820; Height = 696; ResizeMode = ResizeMode.CanMinimize; WindowStyle = WindowStyle.None;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Tile.Frozen(0x0A, 0x0B, 0x0D); FontFamily = Outlined.Bss; FontWeight = FontWeights.SemiBold; FontSize = 15;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 44, CornerRadius = new CornerRadius(10), GlassFrameThickness = new Thickness(0, 0, 0, 1), ResizeBorderThickness = new Thickness(0), UseAeroCaptionButtons = false });
        Theme.Use(settings);
        MenuStyles.Apply(Resources);
        Build();

        var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        tick.Tick += (_, _) => UpdateStatus();
        tick.Start();

        PreviewKeyDown += (_, e) =>
        {
            if (_choosing < 0) return;
            e.Handled = true; var key = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
            int code = KeyInterop.VirtualKeyFromKey(key), held = (int)Keyboard.Modifiers & 7;
            if (key == Key.Escape) StopChoosing(); else if (_choosing < FirstHot) ChooseKey(code); else if (!Hotkeys.IsHeld(code)) ChooseKey(Hotkeys.Make(code, held)); // Ctrl, Alt og Shift alene venter på den næste
        };
        PreviewMouseDown += (_, e) =>
        {
            if (_choosing < 0) return;
            int key = e.ChangedButton switch { MouseButton.Middle => 4, MouseButton.XButton1 => 5, MouseButton.XButton2 => 6, _ => 0 };
            if (key == 0) { StopChoosing(); return; } // et almindeligt klik fortryder
            e.Handled = true; ChooseKey(key);
        };
        Deactivated += (_, _) => StopChoosing();

        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(h)!.AddHook(OnMessage);
            TakeKeys(); ShowKeys();
        };
        FloatingWindow.PlaceChanged += () => _unsaved = true;
        Closing += (_, _) =>
        {
            tick.Stop(); _fetching?.Cancel(); _signing?.Cancel();
            FreeKeys();
            Prices?.Close(); _turner.Dispose(); foreach (var m in _overlay.Macros) m.Dispose(); if (_unsaved) { _unsaved = false; _settings.Save(); _profiles.Save(_settings); }
        };
    }

    private void Build()
    {
        Icon = LoadImage(_settings.Blue ? "apollo_blue" : "apollo");
        _pages.Clear(); _keyTexts.Clear(); _choosing = -1; _turnText = null; _hotText = null; Array.Clear(_turnKeys); Array.Clear(_hotKeys); _chips.Clear(); _marks.Clear(); _heads.Clear(); _cards.Clear(); _lamps.Clear(); _docks.Clear(); _openHotkeys = null; _channels = null; _bodies.Clear(); _powers = null; _zoom = _width = _height = null;
        _page = new ContentControl { Focusable = false };
        _dot = new() { Width = 12, Height = 12, VerticalAlignment = VerticalAlignment.Center, Stroke = Tile.Frozen(0x16, 0x22, 0x2B), StrokeThickness = 1.5 };
        _status = Label("", 16, FontWeights.Bold); _live = Label("", 14.5); _warnText = Label("", 14, FontWeights.Bold);
        _tileCount = new MenuText("", 14) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 6, 0) }; _liveBox = new();

        _move = TextButton("", ToggleMove);
        _boost = new BigButton(this, ToggleBoost); _boostLines.Clear(); _boostList = null; _boostState = ""; _fieldPick = _fieldLive = null; _wax = _macro = null; Array.Clear(_stingerGo); Array.Clear(_stingerText); _timerRows = null; _timerLines.Clear();
        _warnMove = TextButton("Move menu", MoveAway);
        _moveLens = TextButton("", ToggleMove);
        _warn = WarningBar(); _news = NewsBar(); _again = AgainBar(); ShowAgain(); _updateText = null; _updateGo = null;

        // Fanerne for den del, man er i. De øvrige er der også, men kan ikke ses.
        var tabs = _tabs = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        _groups.Clear(); _rights.Clear(); _right = new ContentControl { Focusable = false, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        // Hver række i bikagen på forsiden er én del, og de samme fire dele står nederst på alle sider.
        AddPage(tabs, "Home", "Home", HomePage);
        for (int i = 0; i < Parts.Length; i++) foreach (var card in Parts[i].Cards) if (MakePage(card.Page) is { } make) AddPage(tabs, Parts[i].Name, card.Page, make);
        _account = null; if (Pro.Offered) AddPage(tabs, "Settings", "Account", AccountPage); else AddPage(tabs, "Settings", "Updates", UpdatesPage);
        var strip = _strip = new Grid { Height = 34, Margin = new Thickness(18, 10, 18, 0) }; strip.Children.Add(tabs); strip.Children.Add(_right);

        // Nederst: de fire dele med forsiden i midten.
        var comb = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 10) };
        for (int i = 0; i < Parts.Length; i++) { if (i == 2) comb.Children.Add(GroupCell("Home", null)); comb.Children.Add(GroupCell(Parts[i].Name, Parts[i].Glyph)); }

        // Øverst: hvad Apollo ser lige nu, og hvilken hive den er sat til.
        var state = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; _status.Margin = new Thickness(9, 3, 0, 0); state.Children.Add(_dot); state.Children.Add(_status);
        var stateBox = new Cut { Shape = CutShape.Ends, Depth = 11, Child = state, Background = Card, Height = 32, Padding = new Thickness(18, 0, 20, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0) };
        var name = new StackPanel { Orientation = Orientation.Horizontal };
        name.Children.Add(new MenuText("APOLLO", 25, FontWeights.Black) { Margin = new Thickness(0, 4, 0, 0) });
        _note = new MenuText("", 11, edge: 0.17) { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6, 0, 0, 5) }; name.Children.Add(_note);
        var hive = TextButton("", AskHive); var hiveName = HiveName(_settings.Hive, 22); hiveName.Children.OfType<TextBlock>().Single().Foreground = Theme.KeyInk; hive.Content = hiveName; hive.Padding = new Thickness(18, 3, 18, 3); hive.Height = 32; hive.Margin = new Thickness(0, 0, 8, 0); hive.ToolTip = "Switch hive";
        System.Windows.Automation.AutomationProperties.SetName(hive, "Switch hive"); WindowChrome.SetIsHitTestVisibleInChrome(hive, true);
        var caption = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        caption.Children.Add(hive); caption.Children.Add(CaptionButton(IcoMin, "Minimize", () => WindowState = WindowState.Minimized)); caption.Children.Add(CaptionButton(IcoClose, "Close Apollo", Close));
        var head = new Grid { Height = 48 }; head.Children.Add(stateBox); head.Children.Add(new Cut { Shape = CutShape.Ends, Depth = 12, Child = name, Background = Theme.Board, BorderBrush = Theme.Key, BorderThickness = new Thickness(1.5), Height = 36, Padding = new Thickness(22, 0, 18, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false }); head.Children.Add(caption);

        // Den sorte bikage, maskerne eller brugerens eget billede bagved det hele.
        var root = _root = new Grid(); ShowBackground();
        var foot = new Grid { Height = 104 }; foot.Children.Add(new Border { Background = Theme.Board, Opacity = 0.8, BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 1.5, 0, 0), Height = 64, VerticalAlignment = VerticalAlignment.Bottom }); foot.Children.Add(comb);
        _page.Margin = new Thickness(18, 9, 18, 0);
        var frame = new DockPanel(); DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(strip, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom); frame.Children.Add(head); frame.Children.Add(strip); frame.Children.Add(foot); frame.Children.Add(_page);
        root.Children.Add(frame);
        Content = _picking ? HiveScreen() : root;
        // De to slags hive har ikke lige mange sider, så den findes på navnet.
        (_pages.Find(p => System.Windows.Automation.AutomationProperties.GetName(p) == _shownName) ?? _pages[0]).IsChecked = true;
        Changed();
    }

    // ---------- Sider ----------

    /// <summary>En celle på forsiden og siden bag den.</summary>
    private sealed record HomeCard(string Page, string Glyph, string Sub);
    /// <summary>De fire dele. Hver anden række på forsiden er rykket en halv celle, så de passer ind i hinanden.</summary>
    private static readonly (string Name, string Glyph, HomeCard[] Cards)[] Parts =
    [
        ("On screen", IcoTiles, [new("Tiles", IcoTiles, "Your buffs"), new("Zoom", IcoRate, "Big numbers"), new("Boost", IcoBoost, "Honey made"), new("Timers", IcoTimer, "Dispensers")]),
        ("Alerts", IcoVoice, [new("Incoming", IcoWarn, "Big signs"), new("Voice", IcoVoice, "Talks to you")]),
        ("Items", IcoMacro, [new("Wax", IcoWax, "Counts wax"), new("Macro", IcoMacro, "What you got"), new("Hotbar macro", IcoPlay, "Presses slots"), new("Values", IcoPrice, "Sticker prices")]),
        ("Settings", IcoGear, [new("Sizes", IcoSize, "How big it is"), new("Profiles", IcoProfile, "Your setups"), new("Miscellaneous", IcoGear, "Theme, hotkeys")]),
    ];
    private Func<UIElement>? MakePage(string name) => name switch
    {
        "Tiles" => TilesPage, "Zoom" => ZoomPage, "Boost" => BoostPage, "Timers" => TimersPage, "Sizes" => SizesPage, "Incoming" => IncomingPage, "Voice" => VoicePage, "Wax" => PuffPage, "Macro" => MacroPage,
        "Hotbar macro" => StingerPage, "Values" => ValuesPage, "Profiles" => ProfilesPage, "Miscellaneous" => MiscPage, _ => null
    };

    private UIElement HomePage()
    {
        // Hver side har én celle. Et klik åbner den, og den lille knap i cellen slår den til og fra. Lyser cellen, er den slået til.
        var page = new StackPanel(); page.Children.Add(_warn); page.Children.Add(_again); page.Children.Add(_news);
        const double wide = 112, high = 127, gap = 4; int most = Parts.Max(p => p.Cards.Length); var comb = new Canvas { Width = most * (wide + gap) - gap, Height = (Parts.Length - 1) * (high * 0.75 + gap) + high };
        for (int y = 0; y < Parts.Length; y++) for (int i = 0; i < Parts[y].Cards.Length; i++)
        {
            var cell = CellFor(Parts[y].Cards[i]); cell.Width = wide; cell.Height = high; Canvas.SetLeft(cell, (i + y % 2 * 0.5) * (wide + gap)); /* hver anden række er rykket en halv celle, også når den er kortere */ Canvas.SetTop(cell, y * (high * 0.75 + gap)); comb.Children.Add(cell);
        }
        _live.TextWrapping = TextWrapping.Wrap; _live.Margin = new Thickness(0, 3, 0, 1);
        var seen = new DockPanel(); var seenTitle = Heading("What I see right now"); seenTitle.Margin = new Thickness(0, 0, 0, 5); DockPanel.SetDock(seenTitle, Dock.Top); seen.Children.Add(seenTitle);
        var demo = PowerSwitch(Powers.Single(p => p.Page == "Demo"), "Mini", "Demo with fake numbers"); demo.HorizontalAlignment = HorizontalAlignment.Left; demo.Margin = new Thickness(0, 7, 0, 0); DockPanel.SetDock(demo, Dock.Bottom); seen.Children.Add(demo); seen.Children.Add(Scroll(_liveBox));
        var both = new DockPanel { Margin = new Thickness(0, 4, 0, 0) }; DockPanel.SetDock(comb, Dock.Left); both.Children.Add(comb);
        both.Children.Add(new Cut { Child = seen, Depth = 18, Background = Card, BorderBrush = Theme.Line, BorderThickness = new Thickness(1.5), Padding = new Thickness(16, 12, 8, 11), Margin = new Thickness(14, 0, 0, 0), Height = comb.Height });
        page.Children.Add(both);
        // Knappen alene var svær at forstå, så den har sin egen række med en forklaring, der skifter, mens man flytter.
        var place = new DockPanel(); _move.MinWidth = 140; _move.VerticalAlignment = VerticalAlignment.Center; (_move.Parent as Panel)?.Children.Remove(_move); DockPanel.SetDock(_move, Dock.Right); place.Children.Add(_move);
        var keys = TextButton("Hotkeys", ShowHotkeys); keys.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(keys, Dock.Right); place.Children.Add(keys);
        var hand = Glyph(IcoMove, 24, Ink); hand.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(hand, Dock.Left); place.Children.Add(hand);
        _moveTitle = Label("", 16, FontWeights.Bold); _moveText = Label("", 14); _moveText.TextWrapping = TextWrapping.Wrap; _moveText.Margin = new Thickness(0, 1, 10, 0);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) }; words.Children.Add(_moveTitle); words.Children.Add(_moveText); place.Children.Add(words);
        var moveCard = CardOf(place); moveCard.Margin = new Thickness(0, 8, 0, 4); page.Children.Add(moveCard); ShowMove();
        return Scroll(page);
    }

    private TextBlock? _moveTitle, _moveText;

    private void ShowMove()
    {
        if (_moveTitle is null || _moveText is null) return;
        _moveTitle.Text = _moving ? "Now drag things with your mouse" : "Move tiles and windows on your screen";
        _moveText.Text = _moving ? "Everything with a blue frame can be dragged. Click Lock in place when you are done." : "Click Move things, drag each one to where you want it, then lock it in place.";
    }

    private UIElement TilesPage()
    {
        UniformGrid Four() => new() { Columns = 4, Margin = new Thickness(-2, -2, 2, -2) };
        var grid = Four(); var petals = Four(); var all = new List<(string Id, ToggleButton Box)>();
        // Bladene er der 13 af, og næsten ingen bruger dem, så de har deres egen knap. I hvid hive er to af dem vigtige.
        bool Petal(string id) => Catalog.PetalIds.Contains(id) && !(_settings.White && (id is "whitepetal" or "blackpetal"));
        ToggleButton Pick(string id, string label, bool on, Action<bool> set)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            var much = Label("", 11, FontWeights.Bold); much.Foreground = Brushes.White; var bigger = new Border { Child = much, Background = Brushes.Black, CornerRadius = new CornerRadius(4), Padding = new Thickness(3, 1, 3, 0), Margin = new Thickness(-4, 0, -4, -5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom }; content.Children.Add(new Grid { Children = { IconImage(id, 28), bigger } });
            var text = Label(label, label.Length > 13 ? 13 : 15, FontWeights.Bold); text.Margin = new Thickness(7, 3, 0, 0); text.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(text);
            var box = new ToggleButton { Content = content, IsChecked = on, Style = (Style)Resources["Pick"], Margin = new Thickness(2) };
            System.Windows.Automation.AutomationProperties.SetName(box, label);
            box.Click += (_, _) => { set(box.IsChecked == true); Changed(); }; void Sized() { int size = _settings.SizeOf(id); bigger.Visibility = size == 100 ? Visibility.Collapsed : Visibility.Visible; much.Text = (size / 100.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x"; } Sized(); box.MouseRightButtonUp += (_, e) => { e.Handled = true; int size = TileGrid.Next(_settings.SizeOf(id)); if (size == 100) _settings.TileSizes.Remove(id); else _settings.TileSizes[id] = size; Sized(); Changed(); }; // kun den her flise bliver større
            return box;
        }
        foreach (var (id, label) in Catalog.TilesFor(_settings.Hive).Select(b => (b.Id, b.Label)).Concat(Catalog.CountersFor(_settings.Hive).Select(c => (c.Id, c.Label))))
        {
            var box = Pick(id, label, !_settings.Hidden.Contains(id), on => { if (on) _settings.Hidden.Remove(id); else _settings.Hidden.Add(id); });
            all.Add((id, box)); (Petal(id) ? petals : grid).Children.Add(box);
        }
        // En blandet hive kan også bruge fliser fra de to andre. En, der hører til i dem begge, står kun ét sted.
        var others = new StackPanel { Tag = "others" }; var had = new HashSet<string>();
        others.Children.Add(Hint("Do you have a mixed hive? Pick any tile here, and Apollo looks for it too."));
        foreach (string hive in Catalog.Hives.Where(h => h != _settings.Hive))
        {
            var more = Four(); more.Margin = new Thickness(-2, 2, 2, 4);
            foreach (var (id, label) in Catalog.OtherBuffs(_settings.Hive).Where(b => Catalog.Fits(b.Hive, hive)).Select(b => (b.Id, b.Label)).Concat(Catalog.OtherCounters(_settings.Hive).Where(c => Catalog.Fits(c.Hive, hive)).Select(c => (c.Id, c.Label))))
                if (had.Add(id)) more.Children.Add(Pick(id, label, _settings.Others.Contains(id), on => { if (on) _settings.Others.Add(id); else _settings.Others.Remove(id); }));
            var name = HiveName(hive, 22); name.Margin = new Thickness(2, 6, 0, 2); others.Children.Add(name); others.Children.Add(more);
        }
        void Petals()
        {
            bool show = all.Any(t => Catalog.PetalIds.Contains(t.Id) && _settings.Hidden.Contains(t.Id));
            foreach (var (id, box) in all) if (Catalog.PetalIds.Contains(id)) { box.IsChecked = show; if (show) _settings.Hidden.Remove(id); else _settings.Hidden.Add(id); }
            Changed();
        }
        void SetAll(Func<string, bool> on)
        {
            foreach (var (id, box) in all) { box.IsChecked = on(id); if (on(id)) _settings.Hidden.Remove(id); else _settings.Hidden.Add(id); }
            Changed();
        }
        var page = new StackPanel(); page.Children.Add(Hint("Click a buff to show it on your screen. Click it again to hide it. Right-click it to make only that one bigger: 1.25x, 1.5x, 2x and back to normal."));
        var quick = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 4, 0, 5) };
        quick.Children.Add(TextButton("All", () => SetAll(_ => true)));
        quick.Children.Add(TextButton("Boost only", () => SetAll(id => Catalog.BoostSet.Contains(id) && (id != "whitepetal" || _settings.Hive == Catalog.White))));
        _tileCount.Margin = new Thickness(10, 4, 0, 0); quick.Children.Add(_tileCount); page.Children.Add(quick);
        page.Children.Add(grid);
        var every = TextButton("All petals on or off", Petals); every.HorizontalAlignment = HorizontalAlignment.Left; every.Margin = new Thickness(0, 2, 0, 5);
        page.Children.Add(Fold(all.Any(t => Petal(t.Id) && !_settings.Hidden.Contains(t.Id)), "Petals from blooms", "Close petals", every, petals));
        page.Children.Add(Fold(_settings.Others.Count > 0, "Tiles from other hives", "Close other hives", others));
        // Hvor de står, og hvordan de ser ud, har sin egen del.
        page.Children.Add(Heading("Where they are"));
        var place = new DockPanel(); var back = TextButton("Put tiles back", () => { _overlay.Regroup(); Changed(); }); _moveTiles = TextButton(_moving ? "Lock in place" : "Move tiles", ToggleMove);
        foreach (var b in new[] { back, _moveTiles }) { b.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(b, Dock.Right); place.Children.Add(b); }
        var how = Label("Press Move tiles, then drag a tile with your mouse. Drag \"Move all\" to move them together.", 14); how.TextWrapping = TextWrapping.Wrap; how.VerticalAlignment = VerticalAlignment.Center; how.Margin = new Thickness(0, 3, 6, 1); place.Children.Add(how); page.Children.Add(CardOf(place));
        page.Children.Add(Slide("Tile background", 0, 100, 5, _settings.TileBack, v => v == 0 ? "see-through" : $"{v:0}%", v => _settings.TileBack = v));
        page.Children.Add(Fold("Change buff times", "Hide buff times", BuffTimes()));
        return PowerBoard("Tiles", page);
    }

    /// <summary>Nogle hives gør buffs kortere eller længere, og det kan ikke ses på ikonet. Her skriver man selv, hvor længe de varer.</summary>
    private UIElement BuffTimes()
    {
        var all = new StackPanel(); var fields = new List<Action>(); var grid = new UniformGrid { Columns = 2, Margin = new Thickness(-2, 0, -2, 0) };
        all.Children.Add(Hint("Does a buff last shorter or longer in your hive? Type how many seconds it lasts when it is full. Leave it empty to use the normal time."));
        var rows = Catalog.BuffsFor(_settings.Hive, _settings.Others).Where(b => b.CanTime && !b.Petal).Select(b => (b.Id, b.Label, b.Normal, Icon: b.Id)).Append((Catalog.AllPetals, "All petals", Catalog.Buffs.First(b => b.ByShape).Normal, "bluepetal"));
        foreach (var (id, label, normal, icon) in rows)
        {
            var row = new DockPanel(); string usual = normal > 0 ? $"{normal:0}" : "";
            var unit = Label("s", 15, FontWeights.Bold); unit.VerticalAlignment = VerticalAlignment.Center; unit.Margin = new Thickness(5, 3, 2, 0); DockPanel.SetDock(unit, Dock.Right); row.Children.Add(unit);
            var type = new TextBox { Width = 58, FontSize = 15, MaxLength = 6, Padding = new Thickness(6, 3, 6, 2), VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right, ToolTip = normal > 0 ? $"Normal: {usual} seconds" : "Apollo does not know this time. Type it, and the tile counts down." };
            System.Windows.Automation.AutomationProperties.SetName(type, "Seconds " + label); DockPanel.SetDock(type, Dock.Right); row.Children.Add(type);
            void Show() { bool own = _settings.BuffTimes.TryGetValue(id, out double mine); type.Text = own ? mine.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : usual; type.FontWeight = own ? FontWeights.ExtraBold : FontWeights.Normal; type.ClearValue(Control.BorderBrushProperty); type.ClearValue(Control.BorderThicknessProperty); }
            void Save()
            {
                string text = type.Text.Trim().TrimEnd((char)115).Trim().Replace((char)44, (char)46);
                if (text == "" || text == usual) _settings.BuffTimes.Remove(id);
                else if (double.TryParse(text, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out double seconds) && seconds is >= 1 and <= 3600) _settings.BuffTimes[id] = Math.Round(seconds, 1);
                else { type.BorderBrush = Tile.Frozen(0xE5, 0x3E, 0x4C); type.BorderThickness = new Thickness(2); return; }
                Show(); Changed();
            }
            type.LostKeyboardFocus += (_, _) => Save(); type.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; Save(); } else if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; Show(); } };
            var picture = IconImage(icon, 26); DockPanel.SetDock(picture, Dock.Left); row.Children.Add(picture);
            var name = Label(label, 14.5, FontWeights.Bold); name.VerticalAlignment = VerticalAlignment.Center; name.Margin = new Thickness(8, 3, 0, 0); row.Children.Add(name);
            Show(); fields.Add(Show); var card = CardOf(row); card.Margin = new Thickness(2); card.Padding = new Thickness(8, 4, 8, 4); grid.Children.Add(card);
        }
        all.Children.Add(grid);
        var back = TextButton("Use normal times", () => { _settings.BuffTimes.Clear(); foreach (var show in fields) show(); Changed(); }); back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 7, 0, 3); all.Children.Add(back);
        return all;
    }

    /// <summary>Alt, der har en størrelse, samlet ét sted.</summary>
    private UIElement SizesPage()
    {
        _zoom = Slide("Honey + pollen", 100, 600, 10, _settings.RateZoom, v => $"{v:0}%", v => _settings.RateZoom = (int)v);
        // Bredde og højde bruges sjældent, så de ligger under More options.
        _width = Slide("Width", 20, 300, 1, _settings.RateWidth, v => $"{v:0}", v => _settings.RateWidth = (int)v);
        _height = Slide("Height", 10, 60, 1, _settings.RateHeight, v => $"{v:0}", v => _settings.RateHeight = (int)v);
        var page = new StackPanel(); StackPanel left = new(), right = new(); page.Children.Add(Two(left, right));
        void Group(string title, params UIElement[] rows)
        {
            var side = title is "Tiles" or "Zoom" ? left : right; side.Children.Add(Heading(title));
            foreach (var row in rows) side.Children.Add(row);
        }
        Group("Tiles",
            Slide("Tile size", 50, 160, 2, _settings.TileSize, v => $"{v:0}", v => _settings.TileSize = v),
            Slide("Columns", 1, Settings.MaxColumns, 1, _settings.Columns, v => $"{v:0}", v => _settings.Columns = (int)v));
        Group("Zoom", _zoom,
            _settings.Blue ? Slide("Pop Star", 100, 600, 10, _settings.PopZoom, v => $"{v:0}%", v => _settings.PopZoom = (int)v)
                : Slide("Star Saw", 100, 600, 10, _settings.StarSawZoom, v => $"{v:0}%", v => _settings.StarSawZoom = (int)v),
            Slide("Coconut Combo", 100, 600, 10, _settings.CoconutZoom, v => $"{v:0}%", v => _settings.CoconutZoom = (int)v),
            _settings.White ? Slide("Gummy Star", 100, 600, 10, _settings.GummyZoom, v => $"{v:0}%", v => _settings.GummyZoom = (int)v) : new Grid(),
            Slide("Stinger", 100, 600, 10, _settings.StingerZoom, v => $"{v:0}%", v => _settings.StingerZoom = (int)v),
            Slide("Field Boost", 100, 600, 10, _settings.FieldBoostZoom, v => $"{v:0}%", v => _settings.FieldBoostZoom = (int)v),
            Slide("Super Smoothie", 100, 600, 10, _settings.SmoothieZoom, v => $"{v:0}%", v => _settings.SmoothieZoom = (int)v),
            Slide("Purple Potion", 100, 600, 10, _settings.PurpleZoom, v => $"{v:0}%", v => _settings.PurpleZoom = (int)v));
        Group("Boost",
            Slide("Boost window", 50, 200, 10, _settings.BoostSize, v => $"{v:0}%", v => _settings.BoostSize = v));
        Group("Trackers",
            Slide("Wax window", 50, 200, 10, _settings.WaxSize, v => $"{v:0}%", v => _settings.WaxSize = v),
            Slide("Item counter window", 50, 200, 10, _settings.MacroSize, v => $"{v:0}%", v => _settings.MacroSize = v),
            Slide("Timers window", 50, 200, 10, _settings.TimerSize, v => $"{v:0}%", v => _settings.TimerSize = v));
        page.Children.Add(More(Heading("Honey + pollen field"), _width, _height));
        return Page("Sizes", Scroll(page));
    }

    /// <summary>Skyderne på Sizes-siden, hvis den er bygget.</summary>
    private UIElement? _zoom, _width, _height;

    private UIElement ZoomPage()
    {
        var page = new StackPanel();
        page.Children.Add(Heading("Zoom in on"));
        var switches = new UniformGrid { Columns = 2, Margin = new Thickness(-2, 0, -2, 0) };
        switches.Children.Add(Switch("Honey", _settings.RateHoney, v => _settings.RateHoney = v));
        switches.Children.Add(_settings.Blue ? Switch("Pop Star", _settings.ShowPop, v => _settings.ShowPop = v) : Switch("Star Saw", _settings.ShowStarSaw, v => _settings.ShowStarSaw = v));
        switches.Children.Add(Switch("Pollen", _settings.RatePollen, v => _settings.RatePollen = v));
        switches.Children.Add(Switch("Coconut Combo", _settings.ShowCoconut, v => _settings.ShowCoconut = v));
        switches.Children.Add(Switch("Stinger", _settings.ShowStinger, v => _settings.ShowStinger = v));
        switches.Children.Add(Switch("Field Boost", _settings.ShowFieldBoost, v => _settings.ShowFieldBoost = v));
        switches.Children.Add(Switch("Super Smoothie", _settings.ShowSmoothie, v => _settings.ShowSmoothie = v));
        switches.Children.Add(Switch("Purple Potion", _settings.ShowPurple, v => _settings.ShowPurple = v));
        if (_settings.White) switches.Children.Insert(2, Switch("Gummy Star", _settings.ShowGummy, v => _settings.ShowGummy = v));
        foreach (FrameworkElement s in switches.Children) s.Margin = new Thickness(2);
        page.Children.Add(switches);
        _moveLens.HorizontalAlignment = HorizontalAlignment.Left; _moveLens.Margin = new Thickness(0, 6, 0, 0);
        page.Children.Add(_moveLens);

        UIElement moveX = Slide("Left / right", -200, 100, 1, _settings.RateMoveX, v => $"{v:0}", v => _settings.RateMoveX = (int)v),
            moveY = Slide("Up / down", -20, 40, 1, _settings.RateMoveY, v => $"{v:0}", v => _settings.RateMoveY = (int)v);
        void Use(ZoomSpec z, int percent)
        {
            _settings.RateZoom = percent; _settings.RateWidth = z.Width; _settings.RateHeight = z.Height; _settings.RateMoveX = z.MoveX; _settings.RateMoveY = z.MoveY; Changed();
            foreach (var (row, value) in new[] { (_zoom, percent), (_width, z.Width), (_height, z.Height), (moveX, z.MoveX), (moveY, z.MoveY) })
                if (row is Grid grid) grid.Children.OfType<Slider>().Single().Value = value;
        }
        var presets = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 0, 0, 5) };
        presets.Children.Add(TextButton("Whole field", () => Use(ZoomSpec.Whole, 250)));
        presets.Children.Add(TextButton("Per second only", () => Use(ZoomSpec.PerSecond, 400)));
        page.Children.Add(More(
            Switch("AI sharpening", _settings.RateSharp, v => _settings.RateSharp = v),
            Heading("What honey and pollen show"), presets, moveX, moveY, PickPart()));
        return PowerBoard("Zoom", page);
    }

    private WrapPanel _picks = null!;
    private TextBlock _pickText = null!;

    /// <summary>Brugeren peger én gang på Stinger og Field Boost i sin egen buff-række. Så ved Apollo helt sikkert, hvordan de ser ud.</summary>
    private UIElement PickPart()
    {
        var part = new StackPanel();
        part.Children.Add(Heading("Is Stinger or Field Boost missing?"));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 0, 0, 3) };
        row.Children.Add(TextButton("Pick Stinger", () => ShowPicks(RowIcons.Stinger)));
        row.Children.Add(TextButton("Pick Field Boost", () => ShowPicks(RowIcons.Boost)));
        row.Children.Add(TextButton("Forget my picks", () => { RowIcons.Clear(RowIcons.Stinger); RowIcons.Clear(RowIcons.Boost); _reader.LoadIcons(); _picks.Children.Clear(); _pickText.Text = PickStatus(); }));
        part.Children.Add(row);
        _pickText = Label("", 14); _pickText.TextWrapping = TextWrapping.Wrap; _pickText.Margin = new Thickness(0, 3, 0, 1); _pickText.Text = PickStatus();
        _picks = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
        var box = new StackPanel(); box.Children.Add(_pickText); box.Children.Add(_picks);
        part.Children.Add(CardOf(box));
        return part;
    }

    private string PickStatus() => "Use it in the game first. Then press Pick and click it here."
        + (_reader.PickedStingers + _reader.PickedBoosts is > 0 and var n ? $" Your own picks: {n}." : "");

    /// <param name="seen">Til test. Ellers de ikoner, der har været i rækken for nylig.</param>
    internal void ShowPicks(string kind, RecentIcons.Seen[]? seen = null, bool every = false)
    {
        _picks.Children.Clear();
        string name = kind == RowIcons.Stinger ? "Stinger" : "Field Boost";
        double now = seen is null ? _reader.Now : seen.Length == 0 ? 0 : seen.Max(s => s.Last);
        seen ??= _reader.Recent;
        var all = seen; var list = seen.Select(s => (Seen: s, Check: RowIcons.Check(kind, s.Icon))).ToArray();
        if (!every) list = [.. list.Where(s => s.Check.Can).OrderByDescending(s => s.Check.Name is not null)];
        string knows = kind == RowIcons.Boost ? $" Apollo already knows all {RowIcons.BuiltInBoosts.Length} fields, so you only need this if one is missing." : "";
        _pickText.Text = list.Length == 0 ? $"I haven't seen a {name} yet. Use one in the game first, then press Pick again.{knows}" : every ? $"Click the {name} icon. Newest first:" : $"These look like a {name}. Click yours.{knows}";
        int n = 0;
        foreach (var (s, check) in list.Take(27))
        {            var px = s.Icon.Pixels;
            var icon = System.Windows.Media.Imaging.BitmapSource.Create(RowIcon.Size, RowIcon.Size, 96, 96, PixelFormats.Bgr32, null, px, RowIcon.Size * 4);
            var image = new Image { Source = icon, Width = 46, Height = 46, Stretch = Stretch.Fill }; RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            double ago = now - s.Last; var when = Label(ago < 3 ? "now" : ago < 60 ? $"{ago:0}s ago" : $"{ago / 60:0}m ago", 11.5, FontWeights.Bold); when.HorizontalAlignment = HorizontalAlignment.Center; when.Foreground = Tile.Frozen(0x16, 0x22, 0x2B);
            var cell = new StackPanel(); cell.Children.Add(image); cell.Children.Add(when);
            if (check.Name is { } field) { var title = Label(field, 11.5, FontWeights.Bold); title.HorizontalAlignment = HorizontalAlignment.Center; title.Foreground = when.Foreground; cell.Children.Insert(1, title); }
            var b = new Button { Content = cell, Style = (Style)Resources["Plain"], Padding = new Thickness(2), Margin = new Thickness(0, 0, 4, 4), MinWidth = 56 };
            System.Windows.Automation.AutomationProperties.SetName(b, "Icon " + ++n);
            b.Click += (_, _) =>
            {
                if (check.Name is { } known) { _picks.Children.Clear(); _pickText.Text = $"Apollo already knows {known}. You don't need to pick it."; return; }
                bool ok = RowIcons.Add(kind, s.Icon);
                _picks.Children.Clear();
                if (!ok) { _pickText.Text = "That one can't be used. Press Pick and try again."; return; }
                _reader.LoadIcons(); _pickText.Text = PickStatus();
            };
            _picks.Children.Add(b);
        }
        if (!every && all.Length > 0) { var more = TextButton("Show every icon", () => ShowPicks(kind, all, true)); more.VerticalAlignment = VerticalAlignment.Center; _picks.Children.Add(more); }
    }

    /// <summary>Blå og hvid hive: de store beskeder på skærmen, lige før stjernen og Coconut Combo kommer.</summary>
    private UIElement IncomingPage()
    {
        // Hver besked har sin egen del med det, der hører til den.
        var page = new StackPanel(); page.Children.Add(Hint("Big signs in the middle of your screen, so you don't miss it."));
        if (!_settings.Blue && !_settings.White)
        {
            page.Children.Add(Heading("Dark Flames")); page.Children.Add(Switch("Make Dark Flames after X-Flame", _settings.SignalDark, v => _settings.SignalDark = v));
            page.Children.Add(Slide("Seconds after X-Flame", 0, 8, 1, _settings.DarkWait, v => $"{v:0} s", v => _settings.DarkWait = (int)v));
            page.Children.Add(Hint("It comes when the flames are ready. Hit them all with your Dark Scythe."));
        }
        else
        {
            page.Children.Add(Heading(_settings.White ? "Gummy Star" : "Pop Star"));
            page.Children.Add(_settings.White ? Switch("Gummy Star incoming", _settings.SignalGummy, v => _settings.SignalGummy = v) : Switch("Pop Star incoming", _settings.SignalPop, v => _settings.SignalPop = v));
            page.Children.Add(_settings.White ? Hint("The game shows no number on Gummy Star, so Apollo tells you when its cooldown is over and it can come again.") : StarAt("Pop Star at count"));
            page.Children.Add(Heading("Coconut")); page.Children.Add(Switch("Coconut incoming", _settings.SignalCoconut, v => _settings.SignalCoconut = v));
            page.Children.Add(Slide("Coconut at count", 20, 39, 1, _settings.VoiceCoconutAt, v => $"{v:0}/40", v => _settings.VoiceCoconutAt = (int)v));
        }
        page.Children.Add(Heading("Golden Cogmower in Robo Bear Challenge")); page.Children.Add(Switch("Golden Cogmower can spawn", _settings.SignalCog, v => _settings.SignalCog = v));
        page.Children.Add(Hint("The sign stays for the whole round in every round where one can spawn:\nonce in round 3, 4 or 6, once in 12, 14 or 16, and once in 21 or 22.\nLook in Clover, Pineapple, Pumpkin and Mountain Top."));
        page.Children.Add(Heading("The signs")); page.Children.Add(Slide("Size", 50, 200, 10, _settings.SignalSize, v => $"{v:0}%", v => _settings.SignalSize = v));
        var show = TextButton("Test the sign", () => _overlay.TestSignal()); show.HorizontalAlignment = HorizontalAlignment.Left; show.Margin = new Thickness(0, 6, 0, 4); page.Children.Add(show);
        page.Children.Add(Hint("The voice can say these too. Turn that on or off on the Voice page."));
        return PowerBoard("Incoming", page);
    }

    /// <summary>Hvor højt stjernens tæller skal være. Den kommer ved 30.</summary>
    private UIElement StarAt(string text) => Slide(text, 15, 29, 1, _settings.VoiceIncomingAt, v => $"{v:0}/30", v => _settings.VoiceIncomingAt = (int)v);

    private UIElement VoicePage()
    {
        var page = new StackPanel();
        page.Children.Add(Slide("Volume", 1, 100, 1, _settings.VoiceVolume, v => v <= 5 ? $"{v:0}% (almost silent)" : $"{v:0}%", v => _settings.VoiceVolume = v));
        void Hear() => _overlay.Speaker.Say(_settings.Blue ? Speaker.PopIncoming : _settings.White ? Speaker.GummyIncoming : Speaker.Precision);
        page.Children.Add(Heading("Who should talk?"));
        var voices = new UniformGrid { Columns = 3, Margin = new Thickness(-2, 0, -2, 4) };
        foreach (var (id, name, about) in Speaker.Voices)
        {
            var both = new StackPanel(); both.Children.Add(Label(name, 16, FontWeights.Bold)); both.Children.Add(Label(about, 12.5));
            var box = new RadioButton { Content = both, GroupName = "voice", IsChecked = _settings.VoiceName == id, Style = (Style)Resources["Choice"], Margin = new Thickness(2) };
            System.Windows.Automation.AutomationProperties.SetName(box, "Voice " + name);
            box.Checked += (_, _) => { _settings.VoiceName = id; Changed(); Hear(); }; // så hører man den med det samme
            voices.Children.Add(box);
        }
        page.Children.Add(voices);
        var hear = TextButton("Test the voice", Hear); hear.HorizontalAlignment = HorizontalAlignment.Left; hear.Margin = new Thickness(0, 5, 0, 1);
        page.Children.Add(hear);
        page.Children.Add(Heading("Say it when"));
        bool blue = _settings.Blue; bool white = _settings.White; string star = blue ? "Pop Star" : white ? "Gummy Star" : "Scorching Star", brief = blue || white ? star : "Scorch"; var clips = Speaker.StarOf(_settings.Hive);
        if (!blue) page.Children.Add(Switch("Precision is about to end", _settings.VoicePrecision, v => _settings.VoicePrecision = v)); if ((!blue && !white) || _settings.Others.Contains(Catalog.Rage.Id)) page.Children.Add(Switch("Rage x4 is about to end", _settings.VoiceRage, v => _settings.VoiceRage = v));
        page.Children.Add(Switch("Coconut combo incoming", _settings.VoiceCoconut, v => _settings.VoiceCoconut = v));
        page.Children.Add(Switch(brief + " incoming", _settings.VoiceIncoming, v => _settings.VoiceIncoming = v));
        page.Children.Add(Switch(star + " starts", _settings.VoiceStar, v => _settings.VoiceStar = v));
        page.Children.Add(Switch(star + " is about to end", _settings.VoiceStarEnding, v => _settings.VoiceStarEnding = v));
        bool red = !blue && !white;
        if (red)
        {
            page.Children.Add(Switch("X-Flame incoming", _settings.VoiceFlame, v => _settings.VoiceFlame = v));
            page.Children.Add(Switch("Make Dark Flames after X-Flame", _settings.VoiceDark, v => _settings.VoiceDark = v));
        }
        if (blue)
        {
            page.Children.Add(Switch("Bubble Bombs incoming", _settings.VoiceBombs, v => _settings.VoiceBombs = v));
            page.Children.Add(Switch("Diamond Drain incoming", _settings.VoiceDrain, v => _settings.VoiceDrain = v));
            page.Children.Add(Switch("Balloon Aura is full", _settings.VoiceAura, v => _settings.VoiceAura = v));
        }
        page.Children.Add(Switch("Golden Cogmower can spawn", _settings.VoiceCog, v => _settings.VoiceCog = v));
        var tune = new StackPanel();
        tune.Children.Add(Slide("Warn before end", 3, 30, 1, _settings.VoiceSeconds, v => $"{v:0} sec", v => _settings.VoiceSeconds = (int)v));
        tune.Children.Add(Slide("Coconut combo at count", 20, 39, 1, _settings.VoiceCoconutAt, v => $"{v:0}/40", v => _settings.VoiceCoconutAt = (int)v));
        if (!white) tune.Children.Add(StarAt(brief + " at count"));
        if (red) tune.Children.Add(Slide("X-Flame at count", 10, 24, 1, _settings.VoiceFlameAt, v => $"{v:0}/25", v => _settings.VoiceFlameAt = (int)v));
        if (red) tune.Children.Add(Slide("Dark Flames after X-Flame", 0, 8, 1, _settings.DarkWait, v => $"{v:0} s", v => _settings.DarkWait = (int)v));
        var tries = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 6, 0, 0) };
        if (!blue) tries.Children.Add(TextButton("Test Precision", () => _overlay.Speaker.Say(Speaker.Precision)));
        tries.Children.Add(TextButton("Test Coconut", () => _overlay.Speaker.Say(Speaker.CoconutIncoming)));
        tries.Children.Add(TextButton("Test incoming", () => _overlay.Speaker.Say(clips.Comes)));
        tries.Children.Add(TextButton("Test Cogmower", () => _overlay.Speaker.Say(Speaker.Cog)));
        tries.Children.Add(TextButton("Test " + star, () => _overlay.Speaker.Say(clips.Begins)));
        var more = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 6, 0, 0) };
        if (blue)
        {
            more.Children.Add(TextButton("Test Bubble Bombs", () => _overlay.Speaker.Say(Speaker.Bombs)));
            more.Children.Add(TextButton("Test Diamond Drain", () => _overlay.Speaker.Say(Speaker.Drain)));
            more.Children.Add(TextButton("Test Balloon Aura", () => _overlay.Speaker.Say(Speaker.AuraFull)));
        }
        else if (red)
        {
            more.Children.Add(TextButton("Test X-Flame", () => _overlay.Speaker.Say(Speaker.XFlame)));
            more.Children.Add(TextButton("Test Dark Flames", () => _overlay.Speaker.Say(Speaker.DarkFlames))); more.Children.Add(TextButton("Test Rage", () => _overlay.Speaker.Say(Speaker.Rage)));
        }
        if (blue) page.Children.Add(More(tune, Heading("Hear it"), tries, more));
        else page.Children.Add(More(Switch("Repeat Precision every 3 seconds", _settings.VoicePrecisionRepeat, v => _settings.VoicePrecisionRepeat = v), tune, Heading("Hear it"), tries, more));
        return PowerBoard("Voice", page);
    }

    /// <summary>Et felt pr. tema med temaets egne farver.</summary>
    private UIElement ThemePicker()
    {
        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(-2, 0, -2, 0) };
        var own = new StackPanel { Visibility = _settings.Theme == Theme.OwnId ? Visibility.Visible : Visibility.Collapsed }; Border? ownDot = null;
        ImageBrush Small(string id) => new(Scenes.Thumb(id)) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Right };
        void Offer(UniformGrid to, Theme.Palette t)
        {
            var dot = new Border { Width = 20, Height = 22, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1.5), BorderBrush = new SolidColorBrush(Theme.Parse(t.Line)), Background = Small(t.Id) };
            var text = Label(t.Name, 13, FontWeights.Bold); text.Margin = new Thickness(5, 2, 0, 0); text.VerticalAlignment = VerticalAlignment.Center;
            var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(dot); row.Children.Add(text); if (t.Id == Theme.OwnId) ownDot = dot;
            var box = new RadioButton { Content = row, GroupName = "theme", IsChecked = Theme.Current.Id == t.Id, Style = (Style)Resources["Choice"], Margin = new Thickness(2) };
            System.Windows.Automation.AutomationProperties.SetName(box, "Theme " + t.Name);
            box.Checked += (_, _) => { _settings.Theme = t.Id; Theme.Use(_settings); ShowBackground(); own.Visibility = t.Id == Theme.OwnId ? Visibility.Visible : Visibility.Collapsed; Changed(); };
            to.Children.Add(box);
        }
        foreach (var t in Theme.All.Append(Theme.Own)) Offer(grid, t);
        void Mix(Action set) { set(); Theme.Use(_settings); ownDot!.Background = Small(Theme.OwnId); ShowBackground(); }
        static string Color(double h) => new[] { "red", "orange", "yellow", "lime", "green", "mint", "cyan", "blue", "deep blue", "purple", "pink", "rose" }[(int)Math.Round(h / 30) % 12];
        own.Children.Add(Slide("Color", 0, 355, 5, _settings.OwnHue, Color, v => Mix(() => _settings.OwnHue = (int)v)));
        own.Children.Add(Slide("Strength", 0, 100, 5, _settings.OwnStrength, v => $"{v:0}%", v => Mix(() => _settings.OwnStrength = (int)v)));
        own.Children.Add(Slide("Brightness", 0, 100, 5, _settings.OwnLight, v => $"{v:0}%", v => Mix(() => _settings.OwnLight = (int)v)));
        own.Children.Add(Slide("Buttons", 0, 355, 5, _settings.OwnButtons, Color, v => Mix(() => _settings.OwnButtons = (int)v)));
        var all = new StackPanel(); all.Children.Add(grid); all.Children.Add(own);
        return all;
    }

    /// <summary>Alle temaernes billeder, så man kan bruge ét temas farver med et andets baggrund.</summary>
    private WrapPanel ScenePicker()
    {
        var wrap = new WrapPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(-1, 5, 0, 2) };
        foreach (var t in Theme.All)
        {
            var b = TextButton("", () => { _settings.Background = Backgrounds.Scene + t.Id; ShowBackground(); Changed(); }); b.Content = new Image { Source = Scenes.Thumb(t.Id), Width = 54, Height = 43 }; b.Padding = new Thickness(1); b.Margin = new Thickness(2); b.ToolTip = t.Name;
            System.Windows.Automation.AutomationProperties.SetName(b, "Scene " + t.Name); wrap.Children.Add(b);
        }
        return wrap;
    }

    /// <summary>Prisvinduet, hvis det er åbent.</summary>
    internal PriceWindow? Prices { get; private set; }

    private UIElement ValuesPage()
    {
        var page = new StackPanel();
        page.Children.Add(Heading("Find a value"));
        var row = new DockPanel();
        var field = new TextBox { MaxLength = 60, FontSize = 17, Style = (Style)Resources["Field"], VerticalContentAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(field, "Find a value");
        var show = TextButton("Show value", () => ShowPrices(field.Text));
        field.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; ShowPrices(field.Text); } };
        DockPanel.SetDock(show, Dock.Right); row.Children.Add(show); row.Children.Add(field);
        page.Children.Add(CardOf(row));
        page.Children.Add(KeyHint(() => "Try \"snow cub\" or \"toy drum\"." + (KeyOf(Hot.Prices) is { } key ? $" In the game: press {key}." : "")));
        page.Children.Add(Heading("Add things up"));
        var calculator = TextButton("Open calculator", ShowCalculator); calculator.HorizontalAlignment = HorizontalAlignment.Left; calculator.Margin = new Thickness(0, 2, 0, 4);
        page.Children.Add(calculator);
        page.Children.Add(Hint("Your things go under Offering, theirs under Looking For. Write full names: \"bear bee\", not \"bbv\"."));
        page.Children.Add(Hint("Live from bssmvalues.com. Their rules say you must be 18 or older."));
        return Page("Values", page);
    }

    private bool _calculated;

    internal void ShowPrices(string text) { Unhide(); if (Prices is { } open) open.Search(text); else OpenPrices(text, false); }
    internal void ShowCalculator() { Unhide(); if (Prices is { } open) open.Calculate(); else OpenPrices("", true); }

    /// <summary>F7 har gemt prisvinduet, men nu bliver der bedt om det.</summary>
    private void Unhide() { if (Prices is { IsVisible: false } away) away.Show(); }

    private void OpenPrices(string text, bool calculator)
    {
        var w = Prices = new PriceWindow(_settings, Resources, () => { _calculated = Prices?.Calculating == true; Prices = null; _unsaved = true; }, text.Trim(), calculator);
        if (Settings.TestMode) { w.ShowActivated = false; w.Left = -9000; w.Top = 100; }
        w.Show();
    }

    /// <summary>F10: åbn prisvinduet dér, hvor man slap, eller luk det igen.</summary>
    internal void TogglePrices() { if (Prices is { IsVisible: false } away) away.Show(); else if (Prices is { } open) open.Close(); else OpenPrices("", _calculated); }

    /// <summary>45° turn: to taster, som brugeren selv vælger.</summary>
    private UIElement TurnPart()
    {
        var page = new StackPanel();
        page.Children.Add(Heading("45° turn"));
        for (int i = 0; i < 2; i++)
        {
            int side = i; string way = side == 0 ? "Turn left" : "Turn right";
            var row = new DockPanel();
            var clear = TextButton("Clear", () => { StopChoosing(); SetTurnKey(side, 0); _turnText!.Text = TurnHelp; }); System.Windows.Automation.AutomationProperties.SetName(clear, "Clear " + way.ToLowerInvariant());
            var pick = _turnKeys[side] = TextButton("", () => { StopChoosing(); _choosing = side; _turner.Pause = true; FreeKeys(); _turnText!.Text = "Press a key or a mouse side button now. Esc: cancel."; ShowTurnKeys(); }); pick.MinWidth = 150;
            DockPanel.SetDock(clear, Dock.Right); DockPanel.SetDock(pick, Dock.Right);
            row.Children.Add(clear); row.Children.Add(pick);
            var name = Label(way, 16, FontWeights.Bold); name.VerticalAlignment = VerticalAlignment.Center; name.Margin = new Thickness(0, 3, 0, 0);
            row.Children.Add(name); page.Children.Add(CardOf(row));
        }
        _turnText = Label(TurnHelp, 14); _turnText.TextWrapping = TextWrapping.Wrap; _turnText.Margin = new Thickness(0, 3, 0, 1);
        page.Children.Add(CardOf(_turnText));
        ShowTurnKeys();
        return page;
    }

    /// <summary>Et bogstav eller tegn drejer også, mens man chatter, så det siger vi kun, når det er relevant.</summary>
    private string TurnHelp => CameraTurn.Name(_settings.TurnLeftKey).Length == 1 || CameraTurn.Name(_settings.TurnRightKey).Length == 1
        ? "Careful: that key also turns the camera while you chat."
        : "Turns your camera 45° in the game with one key. Click a box, then press your key. Best: a mouse side button.";

    private void ShowTurnKeys()
    {
        for (int i = 0; i < 2; i++)
            if (_turnKeys[i] is { } b)
            {
                b.Content = _choosing == i ? "Press a key ..." : CameraTurn.Name(i == 0 ? _settings.TurnLeftKey : _settings.TurnRightKey);
                System.Windows.Automation.AutomationProperties.SetName(b, (i == 0 ? "Turn left key: " : "Turn right key: ") + b.Content);
            }
    }

    private void StopChoosing()
    {
        if (_choosing < 0) return;
        _choosing = -1; _turner.Pause = false; TakeKeys(); if (_turnText is not null) _turnText.Text = TurnHelp; ShowTurnKeys(); ShowKeys();
    }

    internal void ChooseKey(int key)
    {
        if (_choosing < 0) return;
        if (_choosing >= FirstHot) { ChooseHotkey(_choosing - FirstHot, key); return; }
        if ((CameraTurn.Refuse(key) ?? (_settings.Keys.Contains(key) ? "Apollo uses that one. Pick another." : null)) is { } no) { _turnText!.Text = no; return; }
        int side = _choosing; StopChoosing(); SetTurnKey(side, key); _turnText!.Text = TurnHelp;
    }

    private void SetTurnKey(int side, int key)
    {
        // Den samme taste kan ikke dreje begge veje, så den flytter med over.
        if (key != 0 && _settings.TurnLeftKey == key) _settings.TurnLeftKey = 0;
        if (key != 0 && _settings.TurnRightKey == key) _settings.TurnRightKey = 0;
        if (side == 0) _settings.TurnLeftKey = key; else _settings.TurnRightKey = key;
        Changed();
    }

    // ---------- Genvejstaster ----------
    // _choosing er 0 og 1 for 45° turn og herfra for genvejstasterne.
    private const int FirstHot = 2;
    private readonly bool[] _keyTaken = new bool[Hotkeys.Names.Length];
    private readonly Button[] _hotKeys = new Button[Hotkeys.Names.Length];
    private readonly List<Action> _keyTexts = [];
    private TextBlock? _hotText;

    /// <summary>Beder Windows om tasterne. Er en optaget af et andet program, lover menuen den heller ikke.</summary>
    private void TakeKeys()
    {
        FreeKeys(); var h = new WindowInteropHelper(this).Handle;
        for (int i = 0; i < _keyTaken.Length; i++) { int k = _settings.Keys[i]; _keyTaken[i] = k != 0 && !Settings.TestMode && h != IntPtr.Zero && !RegisterHotKey(h, FirstHotkey + i, ModNoRepeat | Hotkeys.Held(k), Hotkeys.Key(k)); }
    }

    /// <summary>Slipper dem igen, også mens der vælges en ny. Ellers ville et tryk på F8 starte et boost i stedet for at blive valgt.</summary>
    private void FreeKeys() { var h = new WindowInteropHelper(this).Handle; if (h != IntPtr.Zero && !Settings.TestMode) for (int i = 0; i < _keyTaken.Length; i++) UnregisterHotKey(h, FirstHotkey + i); }

    internal void Do(Hot what)
    {
        if (what == Hot.Profile) NextProfile(); else if (what == Hot.Prices) TogglePrices(); else if (what == Hot.Boost) ToggleBoost(); else if (what == Hot.Macro) ToggleStinger(0); else if (what == Hot.Macro2) ToggleStinger(1); else if (what == Hot.Tiles) ToggleAll();
    }

    /// <summary>Navnet på tasten, eller null, når der ikke er en, der virker.</summary>
    private string? KeyOf(Hot what) => _settings.Keys[(int)what] is var k && k != 0 && !_keyTaken[(int)what] ? Hotkeys.Name(k) : null;
    private string InBrackets(Hot what) => KeyOf(what) is { } k ? $" ({k})" : "";
    /// <summary>En tekst, der nævner en tast, og som skal skrives om, når tasten bliver ændret.</summary>
    private void KeyText(Action write) { _keyTexts.Add(write); write(); }
    private UIElement KeyHint(Func<string> text) { var t = Label("", 14); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 3, 0, 1); KeyText(() => t.Text = text()); return CardOf(t); }

    private UIElement HotkeyPart()
    {
        var page = new StackPanel(); page.Children.Add(Heading("Hotkeys"));
        for (int i = 0; i < Hotkeys.Names.Length; i++)
        {
            int n = i; var row = new DockPanel();
            var clear = TextButton("Clear", () => { StopChoosing(); SetHotkey(n, 0); }); System.Windows.Automation.AutomationProperties.SetName(clear, "Clear " + Hotkeys.Names[n].ToLowerInvariant());
            var pick = _hotKeys[n] = TextButton("", () => { StopChoosing(); _choosing = FirstHot + n; _turner.Pause = true; FreeKeys(); ShowKeys(); _hotText!.Text = "Press the new key now. You can hold Ctrl, Alt or Shift with it. Esc: cancel."; }); pick.MinWidth = 150;
            DockPanel.SetDock(clear, Dock.Right); DockPanel.SetDock(pick, Dock.Right); row.Children.Add(clear); row.Children.Add(pick);
            var name = Label(Hotkeys.Names[n], 16, FontWeights.Bold); name.VerticalAlignment = VerticalAlignment.Center; name.Margin = new Thickness(0, 3, 0, 0); row.Children.Add(name); page.Children.Add(CardOf(row));
        }
        _hotText = Label("", 14); _hotText.TextWrapping = TextWrapping.Wrap; _hotText.Margin = new Thickness(0, 3, 0, 1); page.Children.Add(CardOf(_hotText));
        var normal = TextButton("Use normal hotkeys", () => { StopChoosing(); _settings.Keys = Hotkeys.Normal; DropTurn(); TakeKeys(); ShowKeys(); Changed(); }); normal.HorizontalAlignment = HorizontalAlignment.Left; normal.Margin = new Thickness(0, 6, 0, 3); page.Children.Add(normal);
        ShowKeys(); return page;
    }

    private void ShowKeys()
    {
        for (int i = 0; i < _hotKeys.Length; i++)
            if (_hotKeys[i] is { } b) { b.Content = _choosing == FirstHot + i ? "Press a key ..." : Hotkeys.Name(_settings.Keys[i]); System.Windows.Automation.AutomationProperties.SetName(b, Hotkeys.Names[i] + " key: " + b.Content); }
        if (_hotText is not null && _choosing < FirstHot)
        {
            var taken = Enumerable.Range(0, _keyTaken.Length).Where(i => _keyTaken[i]).Select(i => Hotkeys.Name(_settings.Keys[i])).ToArray();
            _hotText.Text = taken.Length == 0 ? "Click a box, then press your key. Pick one that no other program uses." : $"Another program is using {string.Join(" and ", taken)}. Pick another.";
        }
        foreach (var write in _keyTexts) write();
    }

    private void ChooseHotkey(int n, int hot)
    {
        if ((Hotkeys.Refuse(hot) ?? (hot == _settings.TurnLeftKey || hot == _settings.TurnRightKey ? "You use that one for 45° turn. Pick another." : null)) is { } no) { _hotText!.Text = no; return; }
        _choosing = -1; _turner.Pause = false; SetHotkey(n, hot);
    }

    private void SetHotkey(int n, int hot)
    {
        // Har en anden af Apollos egne den allerede, bytter de to.
        var keys = (int[])_settings.Keys.Clone(); int other = hot == 0 ? -1 : Array.IndexOf(keys, hot); if (other >= 0) keys[other] = keys[n];
        keys[n] = hot; _settings.Keys = keys; TakeKeys(); ShowKeys(); Changed();
    }

    /// <summary>En tast kan ikke både dreje kameraet og være genvejstast.</summary>
    private void DropTurn() { if (_settings.Keys.Contains(_settings.TurnLeftKey)) _settings.TurnLeftKey = 0; if (_settings.Keys.Contains(_settings.TurnRightKey)) _settings.TurnRightKey = 0; }

    /// <summary>45° turn og alle indstillingerne, samlet ét sted.</summary>
    private UIElement MiscPage()
    {
        var page = new StackPanel();
        var left = new StackPanel(); left.Children.Add(TurnPart());
        var right = new StackPanel(); page.Children.Add(Two(left, right)); var hot = (Panel)Fold("Change hotkeys", "Hide hotkeys", HotkeyPart()); var open = (Button)hot.Children[0]; hot.Children.Remove(open); left.Children.Add(open); page.Children.Add(hot); _openHotkeys = () => { if (hot.Children[0].Visibility != Visibility.Visible) open.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); else ((FrameworkElement)hot.Children[0]).BringIntoView(); }; // knappen står i spalten, og tasterne får hele bredden
        right.Children.Add(Heading("Theme"));
        right.Children.Add(ThemePicker());
        page.Children.Add(Heading("Background"));
        var pictures = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 0, 0, 0) };
        pictures.Children.Add(TextButton("Your own picture", ChooseBackground));
        pictures.Children.Add(TextButton("Bee masks", () => { _settings.Background = Backgrounds.Masks; ShowBackground(); Changed(); }));
        pictures.Children.Add(TextButton("Theme picture", () => { _settings.Background = null; ShowBackground(); Changed(); }));
        var scenes = ScenePicker(); pictures.Children.Add(TextButton("Pick a scene", () => scenes.Visibility = scenes.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible));
        page.Children.Add(pictures); page.Children.Add(scenes);
        page.Children.Add(HelpPhotos());
        var look = new StackPanel();
        look.Children.Add(Slide("How clear the tiles are", 30, 100, 5, _settings.Opacity * 100, v => $"{v:0}%", v => _settings.Opacity = v / 100));
        look.Children.Add(Slide("Turn orange when this much is left", 0, 50, 5, _settings.WarnPercent, v => v == 0 ? "never" : $"{v:0}%", v => _settings.WarnPercent = v));
        var reset = TextButton("Put everything back in place", () => { _overlay.ResetPlaces(); Prices?.Close(); _settings.PriceLeft = _settings.PriceTop = null; Changed(); });
        reset.HorizontalAlignment = HorizontalAlignment.Left; reset.Margin = new Thickness(0, 6, 0, 0);
        page.Children.Add(More( Heading("Tiles"), look, Heading("Hive"), HivePicker(), Switch("Ask for my hive every time Apollo opens", _settings.AskHive, v => _settings.AskHive = v), Heading("More"), Switch("Hide tiles when the buff is not active", _settings.HideInactive, v => _settings.HideInactive = v), reset, Heading("How 45° turn works"), Hint("Each time you press your key, Apollo presses the game's own camera key once. It only works while Roblox is in front. Hotbar macro is the only other part that presses a key. Everything else in Apollo only reads the screen."), Heading("Made with"), MadeWith()));
        return Page("Miscellaneous", Scroll(page));
    }

    /// <summary>Hjælpebilleder, ét ad gangen: hvilke bier der bedst kan lide hvilken frugt, hvilken wax der passer til hvilket beequip, og hvem der skal have Presents først.</summary>
    private UIElement HelpPhotos()
    {
        var place = new Border { Margin = new Thickness(0, 4, 0, 4), Visibility = Visibility.Collapsed };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) }; string? shown = null;
        var title = Heading("Help photos"); title.VerticalAlignment = VerticalAlignment.Center; title.Margin = new Thickness(2, 3, 6, 0); row.Children.Add(title);
        var buttons = new List<Button>();
        foreach (string name in HelpCharts.Names)
        {
            var button = TextButton(name, () =>
            {
                shown = shown == name ? null : name; place.Child = shown is null ? null : HelpCharts.Make(name); place.Visibility = shown is null ? Visibility.Collapsed : Visibility.Visible;
                for (int i = 0; i < buttons.Count; i++) buttons[i].Content = HelpCharts.Names[i] == shown ? "Hide " + shown : HelpCharts.Names[i];
                if (shown is not null) { place.UpdateLayout(); row.BringIntoView(new Rect(0, 0, 1, Math.Min(480, place.ActualHeight + row.ActualHeight + 8))); }
            });
            System.Windows.Automation.AutomationProperties.SetName(button, "Help photo " + name); buttons.Add(button); row.Children.Add(button);
        }
        var all = new StackPanel(); all.Children.Add(row); all.Children.Add(place);
        return all;
    }

    private Grid _root = null!;

    // ---------- Rød, blå eller hvid hive ----------

    private bool _picking;
    private Button? _moveTiles;

    /// <summary>Viser valget mellem rød, blå og hvid hive. Imens kører fliserne videre med den, man brugte sidst.</summary>
    internal void AskHive() { _picking = true; Build(); }

    internal void PickHive(string hive)
    {
        _picking = false; _settings.UseHive(hive); _settings.HivePicked = true;
        Theme.Use(_settings); _overlay.PlaceAll(); Build();
    }

    private static string HiveIcon(string hive) => hive == Catalog.Blue ? "pop" : hive == Catalog.White ? "gummy" : "scorch";
    private static string HiveTitle(string hive) => hive == Catalog.Blue ? "Blue hive" : hive == Catalog.White ? "White hive" : "Red hive";

    private static StackPanel HiveName(string hive, double size)
    {
        var text = Label(HiveTitle(hive), 15, FontWeights.Bold); text.Margin = new Thickness(8, 3, 0, 0); text.VerticalAlignment = VerticalAlignment.Center;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(HiveLogo(hive, size)); row.Children.Add(text);
        return row;
    }

    private static Image HiveLogo(string hive, double size)
    {
        var picture = new Image { Source = LoadBig(HiveIcon(hive)), Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        return picture;
    }

    private static System.Windows.Media.Imaging.BitmapImage LoadBig(string id)
    {
        using var stream = Catalog.BigIconStream(id); var image = new System.Windows.Media.Imaging.BitmapImage();
        image.BeginInit(); image.StreamSource = stream; image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; image.EndInit(); image.Freeze();
        return image;
    }

    /// <summary>De tre små felter i Miscellaneous.</summary>
    private UIElement HivePicker()
    {
        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(-2, 0, -2, 0) };
        foreach (string hive in Catalog.Hives)
        {
            var box = new RadioButton { Content = HiveName(hive, 26), GroupName = "hive", IsChecked = _settings.Hive == hive, Style = (Style)Resources["Choice"], Margin = new Thickness(2) };
            System.Windows.Automation.AutomationProperties.SetName(box, "Use " + HiveTitle(hive));
            box.Checked += (_, _) => PickHive(hive);
            grid.Children.Add(box);
        }
        var all = new StackPanel(); all.Children.Add(grid);
        return all;
    }

    /// <summary>Det første, man ser: tre store kort. Et klik, og menuen kommer frem.</summary>
    private UIElement HiveScreen()
    {
        var cards = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (string hive in Catalog.Hives)
        {
            bool last = _settings.Hive == hive; var colors = Theme.All.First(t => t.Id == (hive == Catalog.White ? Plain.White : hive));
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(HiveLogo(hive, 116));
            stack.Children.Add(new MenuText(HiveTitle(hive), 34, FontWeights.Black) { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) });
            stack.Children.Add(new MenuText(last && _settings.HivePicked ? "Last used" : " ", 16) { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) });
            // Enter og Esc tager den, man brugte sidst.
            var card = new Button { Content = stack, Style = (Style)Resources["HiveCell"], Width = 248, Height = 286, Margin = new Thickness(4, 0, 4, 0), IsDefault = last, IsCancel = last, Background = new SolidColorBrush(Theme.Parse(last ? colors.Card : colors.Board)) };
            System.Windows.Automation.AutomationProperties.SetName(card, "Pick " + HiveTitle(hive));
            card.Click += (_, _) => PickHive(hive);
            cards.Children.Add(card);
        }
        var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        middle.Children.Add(new MenuText("Pick your hive", 44, FontWeights.Black) { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 18) });
        middle.Children.Add(cards);
        middle.Children.Add(new MenuText("Apollo remembers it. You can switch any time at the top of the menu", 17) { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 0) });
        var caption = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 12, 0) };
        caption.Children.Add(CaptionButton(IcoMin, "Minimize", () => WindowState = WindowState.Minimized));
        caption.Children.Add(CaptionButton(IcoClose, "Close Apollo", Close));
        var screen = new Grid { Background = _root.Background };
        screen.Children.Add(middle); screen.Children.Add(caption);
        return screen;
    }

    private void ShowBackground() =>
        _root.Background = new ImageBrush(Backgrounds.Pick(_settings.Background, _settings.Blue)) { Stretch = Stretch.UniformToFill };

    private void ChooseBackground()
    {
        var pick = new Microsoft.Win32.OpenFileDialog { Title = "Choose a background for Apollo", Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.tif;*.tiff;*.heic|All files|*.*" };
        if (pick.ShowDialog(this) == true && !SetBackground(pick.FileName))
            MessageBox.Show(this, "That picture could not be opened. Try a PNG or JPG.", "Apollo");
    }

    internal bool SetBackground(string file)
    {
        if (Backgrounds.Import(file) is not { } name) return false;
        _settings.Background = name; ShowBackground(); Changed();
        return true;
    }

    /// <summary>Profilerne: vælg, opret, omdøb og slet.</summary>
    private UIElement ProfilesPage()
    {
        var page = new StackPanel();
        page.Children.Add(Heading("Click one to use it"));
        for (int i = 0; i < _profiles.All.Count; i++)
        {
            int number = i; bool active = i == _profiles.Active;
            var name = Label(_profiles.All[i].Name, 16, FontWeights.Bold);
            var state = Label(active ? "In use" : "Use", 14); DockPanel.SetDock(state, Dock.Right);
            var row = new DockPanel { LastChildFill = false }; row.Children.Add(state); row.Children.Add(name);
            var box = new RadioButton { Content = row, GroupName = "profile", IsChecked = active, HorizontalContentAlignment = HorizontalAlignment.Stretch, Style = (Style)Resources["Choice"], Margin = new Thickness(0, 2, 0, 2) };
            System.Windows.Automation.AutomationProperties.SetName(box, "Profile: " + _profiles.All[i].Name);
            box.Checked += (_, _) => UseProfile(number);
            page.Children.Add(box);
            if (active) _profileName = name;
        }
        var more = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 6, 0, 0) };
        if (_profiles.All.Count < ProfileStore.Max) more.Children.Add(TextButton("New profile", () => { if (_profiles.Add(_settings)) ProfileChanged(); }));
        more.Children.Add(TextButton("Import profile", ChooseImport));
        more.Children.Add(TextButton("Export this profile", ChooseExport));
        page.Children.Add(more);
        if (_profileNote is not null) page.Children.Add(Hint(_profileNote));

        page.Children.Add(Heading("The one in use"));
        var edit = new DockPanel();
        var remove = TextButton("Delete", () => { });
        bool sure = false;
        remove.Click += (_, _) =>
        {
            if (!sure) { sure = true; remove.Content = "Click again to delete"; return; }
            if (_profiles.RemoveActive(_settings)) ProfileChanged();
        };
        remove.IsEnabled = _profiles.All.Count > 1;
        DockPanel.SetDock(remove, Dock.Right); edit.Children.Add(remove);
        var label = Label("Name", 15); label.VerticalAlignment = VerticalAlignment.Center; label.Margin = new Thickness(0, 3, 12, 0);
        edit.Children.Add(label);
        var field = new TextBox { Text = _profiles.All[_profiles.Active].Name, MaxLength = ProfileStore.MaxName, Style = (Style)Resources["Field"] };
        System.Windows.Automation.AutomationProperties.SetName(field, "Profile name");
        field.TextChanged += (_, _) => { _profileName!.Text = _profiles.All[_profiles.Active].Name = ProfileStore.Clean(field.Text, "Profile"); _unsaved = true; };
        edit.Children.Add(field);
        page.Children.Add(CardOf(edit));
        page.Children.Add(KeyHint(() => "Everything you change is saved in the profile. Export makes a file for a friend, with your background picture in it." + (KeyOf(Hot.Profile) is { } key ? $" In the game: press {key} for the next profile." : "")));
        return Page("Profiles", Scroll(page));
    }

    private TextBlock? _profileName;
    /// <summary>Hvad der skete ved den sidste import eller eksport. Vises, til siden bygges igen.</summary>
    private string? _profileNote;
    private const string ProfileFilter = "Apollo profile|*" + ProfileStore.Extension;

    private void ChooseExport()
    {
        string name = string.Concat(_profiles.All[_profiles.Active].Name.Select(c => Array.IndexOf(System.IO.Path.GetInvalidFileNameChars(), c) < 0 ? c : '_')).Trim(' ', '.');
        var save = new Microsoft.Win32.SaveFileDialog { Title = "Save this profile as a file", Filter = ProfileFilter, DefaultExt = ProfileStore.Extension, AddExtension = true, FileName = "Apollo - " + (name.Length == 0 ? "Profile" : name) };
        if (save.ShowDialog(this) == true) ExportProfile(save.FileName);
    }

    internal void ExportProfile(string path)
    {
        _profileNote = _profiles.Export(_settings, path) ? $"Saved as {System.IO.Path.GetFileName(path)}. Send that file to a friend." : "The file could not be saved there. Try another folder.";
        Build();
    }

    private void ChooseImport()
    {
        var pick = new Microsoft.Win32.OpenFileDialog { Title = "Choose an Apollo profile", Filter = ProfileFilter + "|All files|*.*" };
        if (pick.ShowDialog(this) == true) ImportProfile(pick.FileName);
    }

    internal void ImportProfile(string path)
    {
        _profileNote = _profiles.Import(_settings, path) ?? $"\"{_profiles.All[_profiles.Active].Name}\" is imported and in use. Your own profiles are still here.";
        _unsaved = true; ProfileChanged();
    }

    private void UseProfile(int number)
    {
        if (number == _profiles.Active) return;
        _profileNote = null;
        _profiles.Use(number, _settings);
        ProfileChanged();
    }

    /// <summary>En anden profil er i brug: flyt vinduerne, skift farver og byg menuen igen med dens tal.</summary>
    private void ProfileChanged()
    {
        Theme.Use(_settings);
        _overlay.PlaceAll();
        Build();
    }

    private const string License = """
        BSD 3-Clause License

        Copyright (c) 2021, Xintao Wang
        All rights reserved.

        Redistribution and use in source and binary forms, with or without modification, are permitted provided that the following conditions are met:

        1. Redistributions of source code must retain the above copyright notice, this list of conditions and the following disclaimer.

        2. Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution.

        3. Neither the name of the copyright holder nor the names of its contributors may be used to endorse or promote products derived from this software without specific prior written permission.

        THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
        """;

    private UIElement MadeWith()
    {
        var page = new StackPanel();
        var by = Label("Item pictures and help photos: drawn for Apollo. The bees and items in the backgrounds are pictures from Bee Swarm Simulator by Onett, found through the community wikis. Apollo is a fan project and is not made by or linked to Onett or Roblox. AI sharpening: Real-ESRGAN by Xintao Wang. Font: Overpass by The Overpass Project Authors, made 13% narrower. Values window: Microsoft Edge WebView2, showing bssmvalues.com.", 14); by.TextWrapping = TextWrapping.Wrap; by.Margin = new Thickness(0, 3, 0, 1);
        page.Children.Add(CardOf(by));
        var licenses = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 6, 0, 0) };
        licenses.Children.Add(TextButton("AI license", () => ShowText("Real-ESRGAN license", License)));
        licenses.Children.Add(TextButton("Font license", () => { using var r = new StreamReader(Catalog.IconStream("font_license")); ShowText("Overpass license", r.ReadToEnd()); }));
        licenses.Children.Add(TextButton("WebView2 license", () => { using var r = new StreamReader(Catalog.IconStream("webview2_license")); ShowText("Microsoft WebView2 license", r.ReadToEnd()); }));
        page.Children.Add(licenses);
        return page;
    }

    private void ShowText(string title, string text)
    {
        var box = new TextBox { Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Padding = new Thickness(16), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Segoe UI"), FontSize = 13 };
        new Window { Title = title, Owner = this, Content = box, Width = 620, Height = 520, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false }.Show();
    }

    private Border WarningBar()
    {
        var row = new DockPanel();
        var icon = Glyph(IcoWarn, 18, Tile.Frozen(0x16, 0x22, 0x2B)); icon.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(_warnMove, Dock.Right); _warnMove.Margin = new Thickness(12, 0, 0, 0);
        _warnText.Foreground = Tile.Frozen(0x16, 0x22, 0x2B); _warnText.TextWrapping = TextWrapping.Wrap; _warnText.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(icon); row.Children.Add(_warnMove); row.Children.Add(_warnText);
        return new Border { Child = row, Background = Tile.Frozen(0xFF, 0xE3, 0x8A), BorderBrush = Tile.Frozen(0x9A, 0x6A, 0x08), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 7, 8, 7), Margin = new Thickness(0, 0, 0, 8) };
    }

    // ---------- Tilstand ----------

    /// <summary>Kaldes efter enhver ændring: opdatér overlayet, menuen og gem med det samme.</summary>
    /// <summary>Giver macroerne deres slots.</summary>
    private void UseMacros() { for (int i = 0; i < StingerMacro.Macros; i++) { var (slots, every) = _settings.Hotbar(i); _overlay.Macros[i].Use(slots, every); } }

    private void Changed()
    {
        if (_pages.Count == 0 || _building) return; // menuen er stadig ved at blive bygget
        _overlay.Refresh();
        _unsaved = true; // gemmes ved næste opdatering, så en skyder ikke skriver til disken hele tiden
        var tiles = Catalog.TilesFor(_settings.Hive).Select(b => b.Id).Concat(Catalog.CountersFor(_settings.Hive).Select(c => c.Id)).ToList();
        int total = tiles.Count, on = tiles.Count(id => !_settings.Hidden.Contains(id));
        int more = _settings.Others.Count(id => !tiles.Contains(id)); _tileCount.Text = $"{on} of {total} are on" + (more > 0 ? $" + {more} more" : "");
        _move.Content = _moving ? "Lock in place" : "Move things";
        ShowMove(); if (_moveTiles is not null) _moveTiles.Content = _moving ? "Lock in place" : "Move tiles";
        _moveLens.Content = _moving ? "Lock in place" : "Move zoom windows";
        _turner.Use(_settings.TurnLeftKey, _settings.TurnRightKey); ShowTurnKeys();
        UseMacros();
        _note.Text = "v" + Version;
        ShowPowers();
        UpdateStatus();
    }

    /// <summary>Alle kontakterne viser, hvad der er slået til. Kaldes også, når en side er bygget, for forsiden kan blive bygget efter resten af menuen.</summary>
    private void ShowPowers()
    {
        foreach (var p in Powers)
        {
            bool isOn = p.Get();
            if (_marks.TryGetValue(p.Page, out var mark)) { mark.Visibility = isOn ? Visibility.Collapsed : Visibility.Visible; }
            if (_lamps.TryGetValue(p.Page, out var lamp)) { lamp.Tag = isOn ? "on" : "off"; }
            if (_heads.TryGetValue(p.Page, out var head)) head.IsChecked = isOn;
            if (_bodies.TryGetValue(p.Page, out var body)) body.Opacity = isOn ? 1 : 0.5;
            if (_cards.TryGetValue(p.Page, out var card))
            {
                card.IsChecked = isOn;
                System.Windows.Automation.AutomationProperties.SetName(card, p.Page == "Demo" && !isOn ? "Demo" : $"{p.Page} {(p.Page == "Tiles" ? "are" : "is")} {(isOn ? "on" : "off")}");
            }
        }
    }

    private void UpdateStatus()
    {
        if (Environment.TickCount64 - _proLooked > 60000) { _proLooked = Environment.TickCount64; if (_signing is null) ShowAgain(); }
        string warning = "";
        bool canMove = false;
        if (_settings.Demo) { _status.Text = "Demo: the numbers are made up"; _dot.Fill = Yellow; }
        else if (!_reader.RobloxFound) { _status.Text = "Waiting for Roblox"; _dot.Fill = Grey; }
        else if (_reader.Hidden)
        {
            _status.Text = "Paused"; _dot.Fill = Yellow;
            canMove = _reader.HiddenByMe;
            warning = canMove ? (Prices is null ? "This menu" : "This menu or the values window") + " covers the top of Roblox, where your buffs are." : "Another window covers the top of Roblox, where your buffs are.";
        }
        else if (_reader.Covering) { _status.Text = "Roblox found"; _dot.Fill = Yellow; warning = "Something from Apollo is on top of your buffs. Click Move things and drag it away."; }
        else { _status.Text = "Roblox found"; _dot.Fill = Green; }
        if (warning.Length == 0 && _settings.Voice && _overlay.Speaker.Failed) warning = "Windows could not play the voice. Check that your speakers or headset are connected.";
        if (FloatingWindow.AllHidden)
        {
            _status.Text = "Everything is hidden"; _dot.Fill = Yellow; canMove = false;
            warning = KeyOf(Hot.Tiles) is { } key ? $"Apollo shows nothing in the game right now. Press {key} to show it again." : "Apollo shows nothing in the game right now. Restart Apollo to show it again.";
        }
        _warnText.Text = warning; _warnMove.Visibility = canMove ? Visibility.Visible : Visibility.Collapsed;
        _warn.Visibility = warning.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        var snap = _overlay.Current();
        var active = Catalog.BuffsFor(_settings.Hive, _settings.Others).Where(b => snap[b].Active).ToList();
        foreach (var b in active)
        {
            var s = snap[b];
            string count = b.Times(s) is { } times ? "  " + times : b.Percent ? $"  {Tile.Number(s.Stacks)}%" : b.MaxStacks > 1 ? $"  x{Tile.Number(s.Stacks)}" : "";
            Chip(b).Text.Text = b.Label + count + (b.Duration > 0 && s.Timed ? $"  {s.Seconds:0}s" : "");
        }
        if (_turnText is not null && _choosing < 0 && _turner.Taken && _settings.TurnLeftKey + _settings.TurnRightKey > 0) _turnText.Text = "Another program is using one of your keys. Pick another.";
        ShowStinger(); ShowBoost(); ShowFields(); _wax?.Show(); _macro?.Show(); ShowTimers();
        _live.Text = _reader.RobloxFound ? "None of the buffs I know are active." : "Open Bee Swarm Simulator and keep the window visible.";
        var want = active.Count > 0 ? active.Select(b => Chip(b).Row).ToList() : [_live];
        if (!want.SequenceEqual(_liveBox.Children.Cast<UIElement>()))
        {
            _liveBox.Children.Clear();
            foreach (var row in want) _liveBox.Children.Add(row);
        }
        if (_unsaved) { _unsaved = false; _settings.Save(); _profiles.Save(_settings); }
    }

    /// <summary>Lille linje med ikon og tal til forsiden.</summary>
    private (UIElement Row, TextBlock Text) Chip(BuffDef b)
    {
        if (_chips.TryGetValue(b.Id, out var known)) return known;
        var text = Label("", 14.5, FontWeights.Bold); text.VerticalAlignment = VerticalAlignment.Center; text.Margin = new Thickness(8, 3, 0, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Width = _settings.Blue || _settings.White ? 236 : 182, Margin = new Thickness(0, 3, 0, 3) };
        row.Children.Add(IconImage(b.Id, 22)); row.Children.Add(text);
        return _chips[b.Id] = (row, text);
    }

    /// <summary>F7: alt på skærmen væk, eller alt frem igen. Også prisvinduet.</summary>
    private void ToggleAll()
    {
        FloatingWindow.AllHidden = !FloatingWindow.AllHidden; if (FloatingWindow.AllHidden && _moving) ToggleMove();
        if (Prices is { } prices) { if (FloatingWindow.AllHidden) prices.Hide(); else { prices.ShowActivated = false; prices.Show(); } }
        Changed();
    }
    /// <summary>F6: den næste profil i rækken, og forfra efter den sidste.</summary>
    internal void NextProfile() => UseProfile((_profiles.Active + 1) % _profiles.All.Count);
    private void ToggleMove() { _moving = !_moving; _overlay.Moving = _moving; Changed(); }

    /// <summary>Flytter menuen ned i bunden af skærmen, væk fra buff-rækken.</summary>
    private void MoveAway()
    {
        // På den skærm, menuen står på.
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleY; var area = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).WorkingArea;
        Top = Math.Max(area.Top / dpi + 150, area.Bottom / dpi - ActualHeight - 8);
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg != WmHotkey) return IntPtr.Zero;
        handled = true;
        Do((Hot)(w.ToInt32() - FirstHotkey));
        return IntPtr.Zero;
    }

    // ---------- Byggeklodser ----------

    /// <summary>Et lille OFF på fanen ved de sider, der er slået fra. Er alt til, er der ro.</summary>
    private readonly Dictionary<string, TextBlock> _marks = [];

    /// <param name="Page">Siden, den hører til.</param>
    /// <param name="Label">Det, der står ved kontakten øverst på siden.</param>
    /// <param name="Name">Navnet til skærmlæsere.</param>
    private sealed record Power(string Page, string Glyph, string Sub, string Label, string Name, Func<bool> Get, Action<bool> Set);
    private Power[] Powers => _powers ??=
    [
        new("Tiles", IcoTiles, "Your buffs", "On screen", "Show the tiles", () => _settings.ShowOverlay, v => _settings.ShowOverlay = v),
        new("Zoom", IcoRate, "Magnifiers", "On screen", "Show zoom windows", () => _settings.ShowRate, v => _settings.ShowRate = v),
        new("Boost", IcoBoost, "Boost window", "On screen", "Show it on screen", () => _settings.ShowBoost, v => _settings.ShowBoost = v),
        new("Wax", IcoWax, "Counts wax", "Counting", "Count my waxes", () => _settings.TrackWax, v => _settings.TrackWax = v),
        new("Macro", IcoMacro, "Counts items", "Counting", "Count my items", () => _settings.TrackMacro, v => _settings.TrackMacro = v),
        new("Timers", IcoTimer, "Dispensers", "On screen", "Show the timers", () => _settings.ShowTimers, v => _settings.ShowTimers = v),
        new("Incoming", IcoWarn, _settings.Blue || _settings.White ? "Star, Coconut" : "Dark Flames", "On screen", "Show incoming on screen", () => _settings.ShowIncoming, v => _settings.ShowIncoming = v),
        new("Voice", IcoVoice, "Talks to you", "Voice", "Use the voice", () => _settings.Voice, v => _settings.Voice = v),
        new("Demo", IcoPlay, "Fake numbers", "Demo", "Demo", () => _settings.Demo, v => _settings.Demo = v),
    ];
    private Power[]? _powers;
    private readonly Dictionary<string, CheckBox> _heads = [];
    private readonly Dictionary<string, UIElement> _bodies = [];
    private readonly Dictionary<string, ToggleButton> _cards = [];

    /// <summary>En side, der kan slås til og fra. Kontakten sidder altid samme sted: øverst til højre.</summary>
    private UIElement PowerBoard(string page, UIElement body)
    {
        var p = Powers.Single(x => x.Page == page);
        var box = _heads[page] = new CheckBox { Content = p.Label, FontSize = 15, FontWeight = FontWeights.Bold, IsChecked = p.Get(), Style = (Style)Resources["Power"], Margin = new Thickness(9, 0, 2, 0) };
        System.Windows.Automation.AutomationProperties.SetName(box, p.Name);
        box.Click += (_, _) => { p.Set(box.IsChecked == true); Changed(); };
        _bodies[page] = body; body.Opacity = p.Get() ? 1 : 0.5;
        return Page(page, Scroll(body), box);
    }

    /// <summary>En lille kontakt: ON eller OFF.</summary>
    private ToggleButton PowerSwitch(Power p, string style, string? text = null)
    {
        var box = new ToggleButton { Style = (Style)Resources[style], Content = text };
        // Kontakten ligger oven på cellen. Uden Handled ville klikket også åbne siden.
        box.Click += (_, e) => { e.Handled = true; p.Set(!p.Get()); Changed(); };
        _cards[p.Page] = box; return box;
    }

    /// <summary>En celle på forsiden: ikon, navn og et par ord om, hvad det er.</summary>
    private Button CellFor(HomeCard card)
    {
        // Teksten har ingen farve selv. Den får cellens, så den kan læses, både når den lyser, og når den ikke gør.
        TextBlock Words(string text, double size, FontWeight weight, double top) => new() { Text = text, FontSize = size, FontWeight = weight, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, top, 0, 0) };
        var icon = Glyph(card.Glyph, 21, null); icon.HorizontalAlignment = HorizontalAlignment.Center;
        var sub = Words(card.Sub, 11.5, FontWeights.SemiBold, 0);
        var all = new StackPanel(); all.Children.Add(icon); all.Children.Add(Words(Shown(card.Page), Shown(card.Page).Length > 9 ? 14.5 : 16.5, FontWeights.Bold, 4)); all.Children.Add(sub);
        var open = new Button { Content = all, Style = (Style)Resources["Door"], Tag = "tool" };
        if (Powers.FirstOrDefault(p => p.Page == card.Page) is { } power) { var box = PowerSwitch(power, "Small"); box.HorizontalAlignment = HorizontalAlignment.Center; box.Margin = new Thickness(0, 3, 0, 0); all.Children.Add(box); _lamps[card.Page] = open; }
        System.Windows.Automation.AutomationProperties.SetName(open, "Open " + card.Page);
        open.Click += (_, _) => ShowPage(card.Page);
        return open;
    }

    private Action? _openHotkeys;
    /// <summary>Tasterne ligger i Miscellaneous. Knappen på forsiden åbner dem med det samme.</summary>
    private void ShowHotkeys() { ShowPage("Miscellaneous"); Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => _openHotkeys?.Invoke()); }

    /// <summary>De celler på forsiden, der lyser, når det bag dem er slået til.</summary>
    private readonly Dictionary<string, Button> _lamps = [];

    private readonly Dictionary<string, ToggleButton> _docks = [];
    /// <summary>En celle nederst: forsiden eller en af de fire dele. Den åbner altid delens første side, så den gør det samme hver gang.</summary>
    private UIElement GroupCell(string text, string? glyph)
    {
        // Forsiden er en celle fra en bikage. De fire andre er almindelige faner med ikonet foran navnet.
        bool home = glyph is null; var all = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Orientation = home ? Orientation.Vertical : Orientation.Horizontal };
        if (home) all.Children.Add(new Image { Source = LoadImage(_settings.Blue ? "apollo_blue" : "apollo"), Width = 44, Height = 44 });
        else { var icon = Glyph(glyph!, 18, null); icon.VerticalAlignment = VerticalAlignment.Center; all.Children.Add(icon); }
        all.Children.Add(new TextBlock { Text = text, FontSize = home ? 13.5 : 15.5, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = home ? new Thickness(0, 1, 0, 0) : new Thickness(9, 3, 0, 0) });
        var cell = _docks[text] = new ToggleButton { Content = all, Style = (Style)Resources[home ? "Dock" : "DockTab"], Width = home ? 88 : 150, Height = home ? 100 : 44, Margin = home ? new Thickness(5, 0, 5, 0) : new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Bottom };
        System.Windows.Automation.AutomationProperties.SetName(cell, "Go to " + text);
        cell.Click += (_, _) => { cell.IsChecked = true; GroupOf(text)[0].IsChecked = true; };
        return cell;
    }

    private StackPanel _tabs = null!;
    private Grid _strip = null!;
    private ContentControl _right = null!;
    private readonly Dictionary<string, UIElement> _rights = [];
    /// <summary>Hver del af menuen og dens faner.</summary>
    private readonly Dictionary<string, List<RadioButton>> _groups = [];
    private List<RadioButton> GroupOf(string name) => _groups.TryGetValue(name, out var g) ? g : _groups[name] = [];

    /// <summary>Navnet, brugeren ser. "Macro" lød som "Hotbar macro", men den tæller kun ting, og "Miscellaneous" sagde ikke, hvad der var i den.</summary>
    private static string Shown(string page) => page switch { "Macro" => "Item counter", "Miscellaneous" => "Look & keys", _ => page };

    private void AddPage(Panel tabs, string part, string text, Func<UIElement> make)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new TextBlock { Text = Shown(text) });
        if (Powers.Any(p => p.Page == text)) { var mark = _marks[text] = new TextBlock { Text = "OFF", FontSize = 11, FontWeight = FontWeights.Black, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 0) }; line.Children.Add(mark); }
        var button = new RadioButton { Content = line, GroupName = "nav", Style = (Style)Resources["Nav"], Margin = new Thickness(0, 0, 4, 0) };
        System.Windows.Automation.AutomationProperties.SetName(button, text);
        int number = _pages.Count; UIElement? page = null; var group = GroupOf(part); group.Add(button);
        // Siden bygges først, når den bliver åbnet. Så er menuen hurtigere fremme.
        button.Checked += (_, _) =>
        {
            if (page is null) { _building = true; try { page = make(); } finally { _building = false; } ShowPowers(); }
            _page.Content = page; _shownPage = number; _shownName = text; _right.Content = _rights.GetValueOrDefault(text);
            foreach (var (name, g) in _groups) { if (_docks.TryGetValue(name, out var cell)) cell.IsChecked = g == group; foreach (var tab in g) tab.Visibility = g == group ? Visibility.Visible : Visibility.Collapsed; }
            _strip.Visibility = text != "Home" ? Visibility.Visible : Visibility.Collapsed;
        };
        tabs.Children.Add(button);
        _pages.Add(button);
    }

    /// <summary>To spalter ved siden af hinanden, nu hvor hele bredden er fri.</summary>
    private static UIElement Two(UIElement left, UIElement right)
    {
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) }); grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(right, 2); grid.Children.Add(left); grid.Children.Add(right); return grid;
    }

    /// <summary>Til test: vis side nummer n.</summary>
    public void ShowPage(int n) => _pages[n].IsChecked = true;
    public void ShowPage(string name) => _pages.Single(p => System.Windows.Automation.AutomationProperties.GetName(p) == name).IsChecked = true;
    internal int PageCount => _pages.Count;

    /// <summary>Det, man sjældent skal bruge, gemt bag én knap, så siden er til at finde rundt på.</summary>
    private UIElement More(params UIElement[] rows) => Fold("More options", "Fewer options", rows);
    private UIElement Fold(string closed, string opened, params UIElement[] rows) => Fold(false, closed, opened, rows);
    /// <param name="start">Er den åben fra start?</param>
    private UIElement Fold(bool start, string closed, string opened, params UIElement[] rows)
    {
        var body = new StackPanel { Visibility = start ? Visibility.Visible : Visibility.Collapsed };
        foreach (var r in rows) body.Children.Add(r);
        var button = TextButton(start ? opened : closed, () => { }); button.HorizontalAlignment = HorizontalAlignment.Left; button.Margin = new Thickness(0, 7, 0, 3);
        button.Click += (_, _) =>
        {
            bool open = body.Visibility != Visibility.Visible;
            body.Visibility = open ? Visibility.Visible : Visibility.Collapsed; button.Content = open ? opened : closed; if (open) { body.UpdateLayout(); body.BringIntoView(); }
        };
        var all = new StackPanel(); all.Children.Add(button); all.Children.Add(body);
        return all;
    }

    private Button TextButton(string text, Action click)
    {
        var b = new Button { Content = text, Style = (Style)Resources["Plain"], Margin = new Thickness(6, 0, 0, 0) };
        b.Click += (_, _) => click();
        return b;
    }

    private Button CaptionButton(string glyph, string name, Action click)
    {
        var b = new Button { Content = Glyph(glyph, 10, null), Style = (Style)Resources["Caption"], ToolTip = name };
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        b.Click += (_, _) => click();
        return b;
    }

    private UIElement Switch(string text, bool value, Action<bool> set)
    {
        var box = new CheckBox { Content = text, IsChecked = value, Style = (Style)Resources["Switch"], Margin = new Thickness(0, 2, 0, 2) };
        box.Click += (_, _) => { set(box.IsChecked == true); Changed(); };
        return box;
    }

    private UIElement Slide(string text, double min, double max, double step, double value, Func<double, string> format, Action<double> set)
    {
        // Skyderen fylder hele rækken og bliver grøn fra venstre, som når en quest er på vej. Teksten ligger ovenpå.
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        var label = Label(text, 15, FontWeights.Bold); label.VerticalAlignment = VerticalAlignment.Center; label.Margin = new Thickness(14, 3, 0, 0); label.IsHitTestVisible = false;
        var number = Label(format(value), 15, FontWeights.Bold); number.VerticalAlignment = VerticalAlignment.Center; number.HorizontalAlignment = HorizontalAlignment.Right; number.Margin = new Thickness(0, 3, 14, 0); number.IsHitTestVisible = false;
        var slider = new BarSlider { Minimum = min, Maximum = max, TickFrequency = step, SmallChange = step, LargeChange = step, IsSnapToTickEnabled = true, Value = value, Style = (Style)Resources["Slide"], VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(slider, text);
        slider.ValueChanged += (_, e) => { number.Text = format(e.NewValue); set(e.NewValue); Changed(); };
        grid.Children.Add(slider); grid.Children.Add(label); grid.Children.Add(number);
        return grid;
    }

    private static Border CardOf(UIElement child) => new Cut { Child = child, Background = Card, Depth = 8, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 2, 0, 2) };

    /// <summary>En side. Navnet står på fanen, og det, der hører til i højre side, sidder på samme linje som fanerne.</summary>
    private UIElement Page(string title, UIElement body, UIElement? right = null)
    {
        if (right is not null) _rights[title] = right;
        return new Cut { Child = body, Depth = 18, Background = Theme.Glazed, BorderBrush = Theme.Line, BorderThickness = new Thickness(1.5), Padding = new Thickness(16, 10, 12, 12), VerticalAlignment = VerticalAlignment.Top };
    }

    private static Outlined Heading(string text) => new MenuText(text, 16) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 6, 0, 1) };

    private static UIElement Hint(string text)
    {
        var t = Label(text, 14); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 3, 0, 1);
        return CardOf(t);
    }

    private static System.Windows.Media.Imaging.BitmapImage LoadImage(string id)
    {
        var image = new System.Windows.Media.Imaging.BitmapImage();
        image.BeginInit(); image.StreamSource = Catalog.IconStream(id); image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; image.EndInit(); image.Freeze();
        return image;
    }

    private static ScrollViewer Scroll(UIElement child) => new() { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };

    private static TextBlock Label(string text, double size, FontWeight? weight = null)
    {
        var t = new TextBlock { Text = text, FontSize = size, FontWeight = weight ?? FontWeights.SemiBold, Foreground = Ink };
        return t;
    }

    internal static TextBlock Glyph(string glyph, double size, Brush? color)
    {
        var t = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        if (color is not null) t.Foreground = color;
        return t;
    }

    private static UIElement IconImage(string id, double size) => new Border { Width = size, Height = size, CornerRadius = new CornerRadius(5), Background = Tile.IconBrush(id) };

    /// <summary>Stor knap på forsiden med ikon, titel og undertekst.</summary>
    private sealed class BigButton
    {
        private readonly TextBlock _icon, _sub;
        private readonly Outlined _title;
        public Button Button { get; }

        public BigButton(MenuWindow owner, Action click)
        {
            _icon = Glyph("", 22, Ink); _icon.HorizontalAlignment = HorizontalAlignment.Left;
            _title = new MenuText("", 19) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-1, 9, 0, 0) };
            _sub = Label("", 14);
            var stack = new StackPanel();
            stack.Children.Add(_icon); stack.Children.Add(_title); stack.Children.Add(_sub);
            Button = new Button { Content = stack, Style = (Style)owner.Resources["Big"], Margin = new Thickness(5) };
            Button.Click += (_, _) => click();
        }

        public void Set(string glyph, string title, string sub, bool on)
        {
            _icon.Text = glyph; _title.Text = title; _sub.Text = sub;
            Button.Background = on ? Theme.On : Card;
            System.Windows.Automation.AutomationProperties.SetName(Button, title + ". " + sub);
        }
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr h, int id, int mods, int vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr h, int id);
}
