using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using D = System.Drawing;

namespace BssOverlay;

/// <summary>Gennemsigtigt vindue, der altid ligger øverst. Klik går igennem til spillet, medmindre man er ved at flytte det.</summary>
public abstract class FloatingWindow : Window
{
    private readonly Border _frame = new() { BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(12) };
    private bool _moving;

    protected FloatingWindow()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Content = _frame;
        // Windows' egen flytning (DragMove) er lavet til vinduer, man kan aktivere, og det kan disse ikke, for spillet skal blive ved med at være forrest.
        // Derfor følger vinduet selv musen, i skærmens rigtige pixels, så det også virker hen over flere skærme.
        MouseLeftButtonDown += (_, e) =>
        {
            if (!_moving) return;
            e.Handled = true; if (e.ClickCount == 2 && DoubleClicked()) return;
            _grab = Cursor0(); _target = null; _source = e.OriginalSource as DependencyObject; CaptureMouse();
        };
        MouseMove += (_, _) => { if (_grab is not null) DragTo(Cursor0()); };
        MouseLeftButtonUp += (_, _) => { if (_grab is not null) { LetGo(); ReleaseMouseCapture(); } };
        LostMouseCapture += (_, _) => LetGo();
        SourceInitialized += (_, _) => { UpdateClickThrough(); if (_place is { } p) MoveTo(p.X, p.Y); };
    }

    /// <summary>F7: alt fra Apollo er væk fra skærmen, også beskederne. Der bliver stadig talt og målt. Det gemmes ikke, så næste gang er alt fremme igen.</summary>
    internal static bool AllHidden { get; set; }
    /// <param name="test">Brugeren har selv trykket på en prøveknap i menuen.</param>
    protected void Appear(bool show, bool test = false)
    {
        show &= Moving || test || !AllHidden;
        if (show != IsVisible) { if (show) Show(); else Hide(); }
    }

    protected UIElement Body { set => _frame.Child = value; }
    /// <summary>Windows laver ingen vinduer smallere end ca. 136 pixels. Så skal det lille stå i hjørnet og ikke i midten.</summary>
    protected void KeepInCorner() { _frame.HorizontalAlignment = HorizontalAlignment.Left; _frame.VerticalAlignment = VerticalAlignment.Top; }
    protected virtual void Moved(double left, double top) { }
    /// <summary>Hvilket vindue skal følge musen, når der trækkes her?</summary>
    protected virtual FloatingWindow PickUp(DependencyObject? source) => this;
    /// <summary>Kaldes, når vinduet er sluppet.</summary>
    protected virtual void Dropped() { }
    internal virtual bool DoubleClicked() => false;
    /// <summary>Har brugeren ikke selv flyttet det, må det vige for de andre vinduer.</summary>
    internal virtual bool Yields => false;
    /// <summary>Hvor det helst vil stå, i skærmens rigtige pixels.</summary>
    internal D.Point Wish { get; private set; }
    internal bool Dragging => _grab is not null;
    /// <summary>Noget har fået en ny plads og skal gemmes.</summary>
    internal static event Action? PlaceChanged;
    protected static void RaisePlaceChanged() => PlaceChanged?.Invoke();

    private D.Point? _grab; private D.Size _offset; private FloatingWindow? _target; private DependencyObject? _source; private D.Point? _place;
    internal static Func<D.Point> Cursor0 = () => { GetCursorPos(out var p); return new D.Point(p.X, p.Y); };
    protected static double Scale => GetDpiForSystem() / 96.0;
    internal static double PixelScale => Scale;

    private void DragTo(D.Point mouse)
    {
        if (_grab is not { } from) return;
        if (_target is null)
        {
            if (Math.Abs(mouse.X - from.X) + Math.Abs(mouse.Y - from.Y) < 5) return; // et klik er ikke et træk
            _target = PickUp(_source); if (_target.ScreenArea() is not { } box) { _grab = null; return; }
            _offset = new D.Size(from.X - box.X, from.Y - box.Y);
        }
        var to = mouse - _offset; _target.MoveTo(to.X, to.Y);
    }

    private void LetGo()
    {
        var target = _target; bool moved = _grab is not null && target is not null; _grab = null; _target = null; _source = null;
        if (!moved || target!.ScreenArea() is not { } box) return;
        target.Moved(box.X / Scale, box.Y / Scale); target.Dropped(); PlaceChanged?.Invoke();
    }

    /// <summary>Flytter vinduet til et punkt i skærmens rigtige pixels.</summary>
    internal void MoveTo(int x, int y) { _place = new D.Point(x, y); SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010); }

    /// <summary>Alle skærme, i rigtige pixels.</summary>
    internal static Func<D.Rectangle[]> Screens = () => Array.ConvertAll(System.Windows.Forms.Screen.AllScreens, s => s.Bounds);

    /// <summary>Er stedet ikke på nogen skærm (fx fordi skærm 2 er slukket), flyttes det ind på den nærmeste.</summary>
    internal static D.Point OnScreen(D.Point p)
    {
        const int part = 60; var box = new D.Rectangle(p, new D.Size(part, part)); var all = Screens(); if (all.Length == 0) return p;
        if (all.Sum(s => { var i = D.Rectangle.Intersect(s, box); return i.Width * i.Height; }) >= part * part / 2) return p;
        D.Point Into(D.Rectangle s) => new(Math.Clamp(p.X, s.Left, Math.Max(s.Left, s.Right - part)), Math.Clamp(p.Y, s.Top, Math.Max(s.Top, s.Bottom - part)));
        return all.Select(Into).MinBy(q => Math.Pow((double)q.X - p.X, 2) + Math.Pow((double)q.Y - p.Y, 2));
    }
    private IntPtr Handle => new WindowInteropHelper(this).Handle;

    public bool Moving
    {
        get => _moving;
        set
        {
            _moving = value;
            _frame.BorderBrush = value ? Brushes.DeepSkyBlue : Brushes.Transparent;
            _frame.Background = value ? new SolidColorBrush(Color.FromArgb(90, 0, 90, 160)) : null;
            UpdateClickThrough();
        }
    }

    /// <summary>Til måling: vis vinduerne uden for skærmen, så de ikke forstyrrer spillet.</summary>
    internal static bool OffScreen;

    protected void Place(double? left, double? top, double defaultLeft, double defaultTop)
    {

        static int Pixel(double v) => (int)Math.Round(Math.Clamp(v * Scale, -100000, 100000));
        var at = OnScreen(new D.Point(Pixel(left ?? defaultLeft), Pixel(top ?? defaultTop)));
        Wish = at; if (OffScreen) { Left = -9000; Top = 100; return; }
        if (Handle == IntPtr.Zero) { _place = at; Left = at.X / Scale; Top = at.Y / Scale; } else MoveTo(at.X, at.Y);
    }

    /// <summary>Spil i fuld skærm kan lægge sig øverst, så vi beder om pladsen igen en gang imellem.</summary>
    public void KeepOnTop()
    {
        if (IsVisible && Handle != IntPtr.Zero) SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
    }

    public D.Rectangle? ScreenArea() =>
        IsVisible && Handle != IntPtr.Zero && GetWindowRect(Handle, out var r) ? D.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : null;

    private void UpdateClickThrough()
    {
        if (Handle == IntPtr.Zero) return;
        const int exStyle = -20, transparent = 0x20, toolWindow = 0x80, noActivate = 0x08000000;
        int style = GetWindowLong(Handle, exStyle) | toolWindow | noActivate;
        SetWindowLong(Handle, exStyle, _moving ? style & ~transparent : style | transparent);
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int index, int value);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
}

/// <summary>Finder en fri plads til et vindue.</summary>
internal static class Spots
{
    /// <summary>Står det frit, bliver det stående. Ellers får det den frie plads, der er tættest på den, det helst vil have. Er der ingen, tages den, hvor mindst bliver dækket.</summary>
    public static D.Point Find(D.Rectangle now, D.Point wish, IReadOnlyList<D.Rectangle> taken, D.Rectangle[] screens, double scale)
    {
        int gap = (int)(8 * scale), step = Math.Max(6, (int)(14 * scale)); if (screens.Length == 0) return now.Location;
        double Covered(D.Rectangle r) { double n = 0; foreach (var t in taken) { var i = D.Rectangle.Intersect(t, r); n += (double)i.Width * i.Height; } return n; }
        if (Covered(now) == 0) return now.Location;
        var screen = screens.FirstOrDefault(s => s.Contains(wish), screens[0]); int I(double v) => (int)(v * scale);
        // Buff-rækken øverst, tallene nederst i midten, beskederne nederst til højre og figuren i midten skal helst være fri.
        D.Rectangle[] game = [new(screen.X, screen.Y, screen.Width, I(118)), new(screen.X + screen.Width / 2 - I(290), screen.Bottom - I(175), I(580), I(175)), new(screen.Right - I(360), screen.Bottom - I(420), I(360), I(420)), new(screen.X + screen.Width * 2 / 5, screen.Y + screen.Height * 3 / 10, screen.Width / 5, screen.Height * 2 / 5)];
        var best = now.Location; double least = double.MaxValue; double area = Math.Max(1.0, (double)now.Width * now.Height);
        IEnumerable<int> Line(int from, int to, int want) { yield return Math.Clamp(want, from, Math.Max(from, to)); for (int v = from; v <= to; v += step) yield return v; }
        foreach (int y in Line(screen.Top + gap, screen.Bottom - now.Height - gap, wish.Y))
            foreach (int x in Line(screen.Left + gap, screen.Right - now.Width - gap, wish.X))
            {
                double away = Math.Sqrt(Math.Pow(x - wish.X, 2) + Math.Pow(y - wish.Y, 2)) / screen.Width; if (away >= least) continue;
                var r = new D.Rectangle(x, y, now.Width, now.Height); var wide = r; wide.Inflate(gap, gap); double cost = away, hit = Covered(wide);
                if (hit > 0) cost += 20 + 200 * Covered(r) / area;
                foreach (var g in game) { var i = D.Rectangle.Intersect(g, r); cost += 4.0 * i.Width * i.Height / area; }
                if (cost < least) (least, best) = (cost, r.Location);
            }
        return best;
    }
}

/// <summary>Hvor en enkelt flise står, når den er trukket ud af gruppen.</summary>
public sealed record TileSpot(double Left, double Top);

/// <summary>Én flise i sit eget vindue.</summary>
public sealed class TileWindow : FloatingWindow
{
    private readonly TilesWindow _group;
    private readonly Settings _settings;
    private readonly Viewbox _box;
    public Tile Tile { get; }

    public TileWindow(TilesWindow group, Settings settings, Tile tile)
    {
        _group = group; _settings = settings; Tile = tile; Title = "Apollo tile " + tile.Id;
        Body = _box = new Viewbox { Child = tile, Width = settings.TileSize * settings.SizeOf(tile.Id) / 100 }; KeepInCorner();
        PlaceTile();
    }

    public void PlaceTile() { if (_settings.TilePlaces.TryGetValue(Tile.Id, out var p)) Place(p.Left, p.Top, 0, 0); }

    public void Update(bool on)
    {
        double wide = _settings.TileSize * _settings.SizeOf(Tile.Id) / 100; if (_box.Width != wide) _box.Width = wide;
        Opacity = _settings.Opacity; bool show = on && (_settings.ShowOverlay || Moving);
        Appear(show);
    }

    /// <summary>Giver flisen fri, så den kan sættes ind et andet sted.</summary>
    public void Free() { _box.Child = null; Close(); }

    protected override void Moved(double left, double top) => _settings.TilePlaces[Tile.Id] = new TileSpot(left, top);

    // Slippes den oven på gruppen, hopper den ind i den igen.
    protected override void Dropped()
    {
        var me = Tile.PointToScreen(new Point(Tile.ActualWidth / 2, Tile.ActualHeight / 2));
        if (_group.ScreenArea() is { } all && all.Contains((int)me.X, (int)me.Y)) _group.TakeBack(Tile.Id);
    }

    internal override bool DoubleClicked() { _group.TakeBack(Tile.Id); return true; }
}

public sealed class TilesWindow : FloatingWindow
{
    private readonly Settings _settings;
    private readonly TileGrid _grid = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly Viewbox _scale;
    private readonly List<(Tile Tile, BuffDef? Buff, CounterDef? Counter)> _tiles;
    private readonly Border _all;
    private readonly Dictionary<string, TileWindow> _loose = [];
    private List<Tile> _shown = [];
    private string _layout = "";

    /// <summary>Sekunder, til Gummy Star er klar igen. Pausen er 60 sekunder fra den starter (målt i en video fra spillet).</summary>
    internal double? GummyWait { get; set; }

    /// <summary>De fliser, der er trukket ud af gruppen.</summary>
    internal IEnumerable<TileWindow> Loose => _loose.Values;

    public TilesWindow(Settings settings)
    {
        _settings = settings;
        Title = "Apollo tiles";
        _tiles = Catalog.BuffsFor(Catalog.Blue).Where(b => b.Hive is not null).Concat(Catalog.BuffsFor(Catalog.White).Where(b => b.Hive == Catalog.White)).Concat(Catalog.TilesFor(Catalog.Red)).Select(b => (new Tile(b.Id, b.Label), (BuffDef?)b, (CounterDef?)null))
            .Concat(Catalog.Counters.Select(c => (new Tile(c.Id, c.Label), (BuffDef?)null, (CounterDef?)c))).ToList();
        _scale = new Viewbox { Child = _grid, HorizontalAlignment = HorizontalAlignment.Left };
        // Mens man flytter, trækker man i hele gruppen her og i en enkelt flise alle andre steder.
        _all = new Border
        {
            Background = Tile.Frozen(0x00, 0x9B, 0xE8), CornerRadius = new CornerRadius(9), Height = 22, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.SizeAll, Visibility = Visibility.Collapsed,
            Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = new Outlined("Move all", 15) { Margin = new Thickness(6, 3, 6, 0) } }
        };
        Body = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Children = { _scale, _all } };
        // Fra start: i højre side, væk fra buff-rækken, quests og hotbar.
        SizeChanged += (_, _) => { if (_settings.TilesLeft is null) PlaceTiles(); };
        PlaceTiles();
    }

    public void PlaceTiles()
    {
        Place(_settings.TilesLeft, _settings.TilesTop, SystemParameters.PrimaryScreenWidth - Math.Max(ActualWidth, 2 * _settings.TileSize) - 20, 130);
        foreach (var w in _loose.Values) w.PlaceTile();
    }

    protected override FloatingWindow PickUp(DependencyObject? source)
    {
        while (source is not null and not Tile) source = source is Visual ? VisualTreeHelper.GetParent(source) : null;
        // Er der kun én flise tilbage, er den selv gruppen.
        if (source is not Tile tile || _grid.Children.Count < 2 || !_grid.Children.Contains(tile)) return this;
        double frame = 2 * VisualTreeHelper.GetDpi(this).DpiScaleX; var at = tile.PointToScreen(new Point(-tile.Margin.Left, -tile.Margin.Top)); // så den ikke hopper, når den løsnes
        _settings.TilePlaces[tile.Id] = new TileSpot((at.X - frame) / Scale, (at.Y - frame) / Scale);
        Arrange0(); return _loose[tile.Id];
    }

    /// <summary>Sætter en flise tilbage i gruppen.</summary>
    internal void TakeBack(string id) { if (_settings.TilePlaces.Remove(id)) { Arrange0(); RaisePlaceChanged(); } }

    /// <summary>Fordeler fliserne mellem gruppen og deres egne vinduer.</summary>
    private void Arrange0()
    {
        var group = _shown.Where(t => !_settings.TilePlaces.ContainsKey(t.Id)).ToList();
        string layout = $"{_settings.Columns}|{_settings.TileSize}|{string.Join(',', group.Select(t => t.Id))}|{string.Join(',', _settings.TilePlaces.Keys)}|{string.Join(',', _settings.TileSizes)}";
        if (layout != _layout)
        {
            _layout = layout;
            _grid.Children.Clear();
            foreach (var (id, w) in _loose.ToArray()) if (!_settings.TilePlaces.ContainsKey(id)) { _loose.Remove(id); w.Free(); }
            foreach (var (tile, _, _) in _tiles) if (_settings.TilePlaces.ContainsKey(tile.Id) && !_loose.ContainsKey(tile.Id)) _loose[tile.Id] = new TileWindow(this, _settings, tile) { Moving = Moving };
            foreach (var (tile, _, _) in _tiles) tile.LayoutTransform = TileGrid.Scale(_loose.ContainsKey(tile.Id) ? 100 : _settings.SizeOf(tile.Id)); foreach (var t in group) _grid.Children.Add(t);
            // Er der flere fliser, end skærmen er høj til, bruges der flere kolonner.
            int maxRows = Math.Max(1, (int)((SystemParameters.PrimaryScreenHeight - 180) / (_settings.TileSize * 146 / 104)));
            int columns = TileGrid.Fit([.. group.Select(t => _settings.SizeOf(t.Id))], _settings.Columns, maxRows);
            _grid.Columns = columns; _grid.InvalidateMeasure();
            _scale.Width = columns * _settings.TileSize;
        }
        foreach (var w in _loose.Values) w.Update(_shown.Contains(w.Tile));
        _all.Visibility = Moving && group.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        Opacity = _settings.Opacity;
        bool show = (_settings.ShowOverlay || Moving) && group.Count > 0;
        Appear(show);
    }

    protected override void Moved(double left, double top) { _settings.TilesLeft = left; _settings.TilesTop = top; }

    public void Update(Snapshot snap)
    {
        bool Own((Tile Tile, BuffDef? Buff, CounterDef? Counter) t) => Catalog.Fits(t.Buff?.Hive ?? t.Counter?.Hive, _settings.Hive);
        bool Mine((Tile Tile, BuffDef? Buff, CounterDef? Counter) t) => Own(t) || _settings.Others.Contains(t.Tile.Id);
        Tile.Back = _settings.TileBack / 100;
        foreach (var (tile, buff, counter) in _tiles.Where(Mine))
        {
            if (buff == Catalog.Bear) { var (bears, icon) = Catalog.BearsNow(snap); if (bears.Active) tile.Picture(icon); tile.ShowBuff(bears, _settings.WarnPercent, bears.Timed, false, bears.Stacks == 1); }
            else if (buff is not null) tile.ShowBuff(snap[buff], _settings.WarnPercent, buff.Duration > 0 && snap[buff].Timed, buff.Percent, buff.MaxStacks <= 1, buff.Times(snap[buff]));
            else if (counter is not null) tile.ShowCounter(snap.Counters.TryGetValue(counter.Id, out var v), v, counter.Max, counter.Ready, counter.Ready ? GummyWait : null);
        }
        _shown = _tiles.Where(t => Own(t) ? !_settings.Hidden.Contains(t.Tile.Id) : Mine(t)).Select(t => t.Tile)
            .Where(t => (t.IsOn || Moving || !_settings.HideInactive)).ToList();
        Arrange0();
    }
}

/// <summary>
/// Ser, hvornår X-Flame går af: tælleren var næsten fyldt og er så begyndt forfra eller blevet bleg, fordi den er på pause.
/// Flammerne er der kun i få sekunder, så det skal ses med det samme.
/// </summary>
public sealed class XFlame
{
    /// <summary>Så længe står beskeden.</summary>
    public const double Lasts = 3;
    private int _high; private double _highAt = double.NegativeInfinity, _highSince = double.NaN, _lowSince = double.NaN;
    public double Fired { get; private set; } = double.NegativeInfinity;
    /// <summary>Er det nu? Beskeden kommer et stykke tid efter X-Flame, så alle flammerne er der, når man slår.</summary>
    public bool Now(double now, double wait) => now - Fired >= wait && now - Fired < wait + Lasts;

    /// <param name="gone">Er cirklen blevet bleg lige nu? Tallet selv huskes lidt længere, så det kan ikke bruges til at se det.</param>
    public void Update(int? count, bool gone, double now)
    {
        // Tallet skal have holdt et øjeblik, så en enkelt fejllæsning ikke bliver til en X-Flame.
        if (count >= 20 && !gone) { if (double.IsNaN(_highSince)) _highSince = now; if (_high > 0 || now - _highSince >= 0.4) { _high = count.Value; _highAt = now; _lowSince = double.NaN; } return; }
        _highSince = double.NaN;
        // En enkelt fejllæsning er ikke nok, og er den været væk længe, er det noget andet, der dækker.
        if (_high == 0 || now - _highAt > 2.5) { _high = 0; _lowSince = double.NaN; return; }
        if (count is > 6 && !gone) { _lowSince = double.NaN; return; }
        if (double.IsNaN(_lowSince)) _lowSince = now;
        if (now - _lowSince >= 0.1) { Fired = now; _high = 0; _lowSince = double.NaN; }
    }
}

/// <summary>De store beskeder på skærmen. Rød: lav Dark Flames ved X-Flame. Blå og hvid: Pop Star eller Gummy Star og Coconut Combo er lige ved at komme.</summary>
public sealed class SignalWindow : FloatingWindow
{
    private const double RowHeight = 58;
    private sealed class Row
    {
        private readonly Outlined _count = new("", 25, FontWeights.Black) { MinWidth = 72, Margin = new Thickness(0, 5, 0, 0) };
        private readonly string _max;
        public readonly Border Pill;
        /// <summary>Står i stedet for tallet, når tælleren er fuld og ikke har noget tal i spillet.</summary>
        public string? Full { get; init; }
        private double _since = double.NaN, _until = double.NegativeInfinity;

        /// <param name="under">En lille linje under teksten.</param>
        public Row(FrameworkElement icon, string text, Color back, int max, string? under = null)
        {
            _max = "/" + max; icon.Margin = new Thickness(-6, 0, 11, 0); icon.VerticalAlignment = VerticalAlignment.Center;
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(icon); var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; line.Children.Add(words);
            words.Children.Add(new Outlined(text, under is null ? 34 : 25, FontWeights.Black) { Margin = new Thickness(0, under is null ? 6 : 3, 0, 0) });
            if (under is not null) words.Children.Add(new Outlined(under, 16, FontWeights.Bold) { Margin = new Thickness(0, -2, 0, 0) });
            line.Children.Add(new Border { Background = Tile.Frozen(0x10, 0x5C, 0xC4), CornerRadius = new CornerRadius(17), Padding = new Thickness(11, 0, 11, 2), Margin = new Thickness(15, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = _count });
            Pill = new Border { Child = line, Height = RowHeight - 6, Margin = new Thickness(0, 3, 0, 3), Padding = new Thickness(17, 0, 15, 0), CornerRadius = new CornerRadius(26), BorderThickness = new Thickness(3), Background = new SolidColorBrush(back), HorizontalAlignment = HorizontalAlignment.Center };
        }

        /// <summary>Teksten i det blå felt, når det ikke er et tal, der tælles op.</summary>
        public void Say(string text) => _count.Text = text;
        /// <summary>Viser beskeden eller skjuler den, uden nogen tæller.</summary>
        public bool Light(bool show, double now)
        {
            Pill.Visibility = show ? Visibility.Visible : Visibility.Collapsed; Pill.BorderBrush = (int)(now * 4) % 2 == 0 ? Brushes.White : Tile.Frozen(0xFF, 0xC9, 0x2E);
            return show;
        }

        /// <summary>Gør beskeden lille og rolig, når den har stået der lidt. Giver, hvor meget af en hel række den så fylder.</summary>
        public double Calm(bool calm)
        {
            Pill.LayoutTransform = calm ? Small : Transform.Identity; if (calm) Pill.BorderBrush = Tile.Frozen(0xFF, 0xC9, 0x2E);
            return calm ? ((RowHeight - 6) * Small.ScaleY + 6) / RowHeight : 1;
        }
        private static readonly ScaleTransform Small = Frozen(); private static ScaleTransform Frozen() { var s = new ScaleTransform(0.62, 0.62); s.Freeze(); return s; }

        /// <param name="allowed">Er stjernen her allerede, er den ikke på vej.</param>
        public bool Update(int? count, int at, bool allowed, double now, bool always)
        {
            // Tallet skal holde et øjeblik, så en enkelt fejllæsning ikke blinker på skærmen.
            if (!allowed) { _since = double.NaN; _until = double.NegativeInfinity; }
            else if (count >= at) { if (double.IsNaN(_since)) _since = now; if (now - _since >= 0.09) _until = now + 0.6; }
            else _since = double.NaN;
            if (count >= at && allowed) _count.Text = Full is { } word && "/" + count == _max ? word : Tile.Number(count) + _max; else if (always && now >= _until) _count.Text = Full ?? at + _max;
            bool show = always || now < _until;
            Pill.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            Pill.BorderBrush = (int)(now * 4) % 2 == 0 ? Brushes.White : Tile.Frozen(0x4F, 0xE3, 0xFF);
            return show;
        }
    }

    private readonly Settings _settings;
    private readonly Row _pop, _gummy, _coconut, _dark, _cog; private double _cogUntil = double.NegativeInfinity; private int? _cogRound; private readonly XFlame _flame = new();
    private readonly Viewbox _scale;
    private double _testUntil = double.NegativeInfinity, _litAt = double.NaN;
    internal const double ReadyStays = 6, CogStays = 12;

    public SignalWindow(Settings settings)
    {
        _settings = settings; Title = "Apollo incoming";
        var star = new Border { Width = 40, Height = 40, Background = Tile.IconBrush("pop") }; RenderOptions.SetBitmapScalingMode(star, BitmapScalingMode.HighQuality);
        _pop = new Row(star, "POP STAR INCOMING", Color.FromArgb(240, 0x0B, 0x1E, 0x46), 30);
        var gummy = new Border { Width = 40, Height = 40, Background = Tile.IconBrush("gummy") }; RenderOptions.SetBitmapScalingMode(gummy, BitmapScalingMode.HighQuality);
        _gummy = new Row(gummy, "GUMMY STAR INCOMING", Color.FromArgb(240, 0x4C, 0x16, 0x5E), 75) { Full = "READY" };
        var flame = new Border { Width = 40, Height = 40, Background = Tile.IconBrush("xflame") }; RenderOptions.SetBitmapScalingMode(flame, BitmapScalingMode.HighQuality);
        _dark = new Row(flame, "MAKE DARK FLAMES", Color.FromArgb(240, 0x3A, 0x12, 0x5C), 25); _dark.Say("NOW");
        _cog = new Row(Gear(40), "GOLDEN COGMOWER CAN SPAWN", Color.FromArgb(240, 0x4A, 0x34, 0x06), 0, "Clover  ·  Pineapple  ·  Pumpkin  ·  Mountain Top");
        _coconut = new Row(ItemPicture.Of("Coconut", 40), "COCONUT INCOMING", Color.FromArgb(240, 0x2B, 0x1A, 0x10), 40);
        Body = _scale = new Viewbox { Child = new StackPanel { Children = { _cog.Pill, _dark.Pill, _pop.Pill, _gummy.Pill, _coconut.Pill } } };
        SizeChanged += (_, _) => { if (_settings.SignalLeft is null) Center(); };
        Center();
    }

    /// <summary>Et gyldent tandhjul, tegnet til Apollo.</summary>
    private static FrameworkElement Gear(double size)
    {
        var shape = new StreamGeometry { FillRule = FillRule.EvenOdd }; const int teeth = 8; double mid = size / 2;
        Point At(double angle, double far) => new(mid + Math.Cos(angle) * far * mid, mid + Math.Sin(angle) * far * mid);
        using (var to = shape.Open())
        {
            for (int i = 0; i < teeth; i++)
            {
                double at = i * 2 * Math.PI / teeth, part = Math.PI / teeth; if (i == 0) to.BeginFigure(At(at - part * 0.45, 0.96), true, true); else to.LineTo(At(at - part * 0.45, 0.96), true, true);
                to.LineTo(At(at + part * 0.45, 0.96), true, true); to.LineTo(At(at + part * 0.7, 0.72), true, true); to.LineTo(At(at + part * 1.3, 0.72), true, true);
            }
            to.BeginFigure(new Point(mid - size * 0.15, mid), true, true); to.ArcTo(new Point(mid + size * 0.15, mid), new Size(size * 0.15, size * 0.15), 0, true, SweepDirection.Clockwise, true, true); to.ArcTo(new Point(mid - size * 0.15, mid), new Size(size * 0.15, size * 0.15), 0, true, SweepDirection.Clockwise, true, true);
        }
        shape.Freeze(); return new System.Windows.Shapes.Path { Data = shape, Fill = Tile.Frozen(0xFF, 0xC9, 0x2E), Stroke = Tile.Frozen(0x5A, 0x3A, 0x04), StrokeThickness = 1.5, Width = size, Height = size };
    }

    /// <summary>Runden lige nu. Kan der komme en Golden Cogmower, står beskeden der, til runden er slut: stor de første sekunder og så lille, så den ikke er i vejen.</summary>
    public void CogRound(int? round, bool begins, double now)
    {
        _cogRound = round is { } r && RoundReader.Cogmower.Contains(r) ? r : null;
        if (begins) { _cog.Say("ROUND " + round); _cogUntil = now + CogStays; }
    }

    public void Center() => Place(_settings.SignalLeft, _settings.SignalTop,
        (SystemParameters.PrimaryScreenWidth - (ActualWidth > 0 ? ActualWidth : 480)) / 2, SystemParameters.PrimaryScreenHeight * 0.2);

    protected override void Moved(double left, double top) { _settings.SignalLeft = left; _settings.SignalTop = top; }

    /// <summary>Viser begge et øjeblik, så man kan se, hvordan de ser ud.</summary>
    public void Test(double now) => _testUntil = now + 4;

    public void Update(Snapshot snap, double now, bool? gone = null)
    {
        bool red = !_settings.Blue && !_settings.White; int? x = snap.Counters.GetValueOrDefault("xflame"); _flame.Update(red ? x : null, gone ?? x is null, now);
        bool dark = _dark.Light(red && (Moving || now < _testUntil || (_flame.Now(now, _settings.DarkWait) && _settings is { ShowIncoming: true, SignalDark: true })), now);
        bool mine = _settings.Blue || _settings.White, all = mine && (Moving || now < _testUntil), on = mine && _settings.ShowIncoming;
        bool pop = _pop.Update(snap.Counters.GetValueOrDefault("pop"), _settings.IncomingAt, on && _settings.Blue && _settings.SignalPop && !snap[Catalog.PopStar].Active, now, all && _settings.Blue);
        // Den lyser, til man bruger den, så beskeden står der kun de første sekunder. Den kommer igen efter næste stjerne.
        bool lit = snap.Counters.GetValueOrDefault("gummy") >= _settings.IncomingAt; if (snap[Catalog.GummyStar].Active) _litAt = double.NaN; else if (lit && double.IsNaN(_litAt)) _litAt = now;
        pop |= _gummy.Update(snap.Counters.GetValueOrDefault("gummy"), _settings.IncomingAt, on && _settings.White && _settings.SignalGummy && !snap[Catalog.GummyStar].Active && now - _litAt < ReadyStays, now, all && _settings.White);
        bool coconut = _coconut.Update(snap.Counters.GetValueOrDefault("coconut"), _settings.VoiceCoconutAt, on && _settings.SignalCoconut, now, all);
        bool example = Moving || now < _testUntil; if (_cogRound is { } at) _cog.Say("ROUND " + at); else if (example) _cog.Say("ROUND 3");
        bool cog = _cog.Light(example || (_cogRound is not null && _settings is { ShowIncoming: true, SignalCog: true }), now); double cogRow = _cog.Calm(!example && now >= _cogUntil);
        double rows = (pop ? 1 : 0) + (coconut ? 1 : 0) + (dark ? 1 : 0) + (cog ? cogRow : 0); _scale.Height = (rows > 0 ? rows : 1) * RowHeight * _settings.SignalSize / 100;
        Appear(pop || coconut || dark || cog, now < _testUntil);
    }
}

public enum Lens { Honey, Pollen, StarSaw, Coconut, Stinger, FieldBoost, PopStar, GummyStar, Smoothie, Purple }

/// <summary>En lup: et af spillets egne felter, vist større. Der er et vindue til hvert felt, så de kan flyttes hver for sig.</summary>
public sealed class RateWindow : FloatingWindow
{
    private const double Round = 18, Edge = 2;
    private readonly Settings _settings;
    private readonly Lens _lens;
    private readonly string _name;
    private readonly Image _image = new() { Stretch = Stretch.Fill };
    private readonly TextBlock _note = Tile.Text(14, FontWeights.SemiBold);
    private readonly IconCard? _card;
    private readonly Viewbox[] _saw = []; private readonly IconCard.Ring? _sawRing; private readonly Outlined? _sawTime;
    private static readonly Brush SawColor = Tile.Frozen(0x35, 0xE0, 0xFF);
    private WriteableBitmap? _bitmap;
    private ZoomPicture? _shown;
    private (int W, int H) _shownSize;
    private double _shownAt = double.NegativeInfinity;
    private readonly LiveSharpener _live = new();
    private Task<(int[] Pixels, int W, int H)>? _work;

    public RateWindow(Settings settings, Lens lens)
    {
        _settings = settings; _lens = lens;
        _name = lens switch { Lens.Honey => "Honey", Lens.Pollen => "Pollen", Lens.StarSaw => "Star Saw", Lens.Coconut => "Coconut Combo", Lens.Stinger => "Stinger", Lens.PopStar => "Pop Star", Lens.GummyStar => "Gummy Star", Lens.Smoothie => "Super Smoothie", Lens.Purple => "Purple Potion", _ => "Field Boost" };
        Title = "Apollo " + _name.ToLowerInvariant();
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        UseLayoutRounding = true;
        _note.TextWrapping = TextWrapping.Wrap; _note.TextAlignment = TextAlignment.Center;
        var grid = new Grid();
        if (lens is Lens.StarSaw or Lens.PopStar or Lens.GummyStar)
        {
            // Ringen ligger bag cirklen og stikker ud hele vejen rundt. Tiden står øverst, så spillets eget tal stadig kan ses.
            _sawRing = new IconCard.Ring { Hollow = true, Width = 164, Height = 164, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            _sawTime = new Outlined("", 62, FontWeights.Black) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 22, 8, 0) };
            _saw = [new Viewbox { Stretch = Stretch.Fill, Child = new Grid { Width = CounterRow.LensWidth * 4, Height = CounterRow.LensHeight * 4, Children = { _sawRing } } }, new Viewbox { Stretch = Stretch.Fill, Child = new Grid { Width = CounterRow.LensWidth * 4, Height = CounterRow.LensHeight * 4, Children = { _sawTime } } }];
            foreach (var v in _saw) v.Visibility = Visibility.Collapsed;
            grid.Children.Add(_saw[0]); grid.Children.Add(_image); grid.Children.Add(_saw[1]);
        }
        else grid.Children.Add(_image);
        grid.Children.Add(_note);
        // De to tællere er rene cirkler uden ramme og bund. Honning og pollen er felter med rund kant.
        if (IsIcon) Body = new Viewbox { Child = _card = new IconCard(lens) };
        else Body = IsCounter ? grid : new Border { Child = grid, Background = Theme.TileBack, BorderBrush = Theme.Accent, BorderThickness = new Thickness(Edge), CornerRadius = new CornerRadius(Round) };
        PlaceRate();
    }

    public Lens Lens => _lens;
    /// <summary>Til måling: hvor gammelt er billedet, når det bliver vist?</summary>
    internal double DelaySum; internal int DelayCount;
    private bool IsCounter => _lens is Lens.StarSaw or Lens.Coconut or Lens.PopStar or Lens.GummyStar;
    /// <summary>Et ikon fra buff-rækken. Vinduet er der kun, mens buffen er der.</summary>
    private bool IsIcon => IsRowIcon(_lens);
    internal static bool IsRowIcon(Lens lens) => lens is Lens.Stinger or Lens.FieldBoost or Lens.Smoothie or Lens.Purple;
    private bool On => _lens switch { Lens.Honey => _settings.RateHoney, Lens.Pollen => _settings.RatePollen, Lens.StarSaw => !_settings.Blue && _settings.ShowStarSaw, Lens.PopStar => _settings.Blue && _settings.ShowPop, Lens.GummyStar => _settings.White && _settings.ShowGummy, Lens.Coconut => _settings.ShowCoconut, Lens.Stinger => _settings.ShowStinger, Lens.Smoothie => _settings.ShowSmoothie, Lens.Purple => _settings.ShowPurple, _ => _settings.ShowFieldBoost };

    private (double W, double H) Size0()
    {
        double zoom = (_lens switch { Lens.StarSaw => _settings.StarSawZoom, Lens.PopStar => _settings.PopZoom, Lens.GummyStar => _settings.GummyZoom, Lens.Coconut => _settings.CoconutZoom, Lens.Stinger => _settings.StingerZoom, Lens.FieldBoost => _settings.FieldBoostZoom, Lens.Smoothie => _settings.SmoothieZoom, Lens.Purple => _settings.PurpleZoom, _ => _settings.RateZoom }) / 100.0;
        return IsIcon ? (RowIcon.Size * zoom * 1.2, RowIcon.Size * zoom * 1.2 * IconCard.High / IconCard.Wide) : IsCounter ? (CounterRow.LensWidth * zoom, CounterRow.LensHeight * zoom) : (_settings.RateWidth * zoom, _settings.RateHeight * zoom);
    }

    /// <summary>Fra start: i venstre side med pollen lige under honning og de to tællere ved siden af hinanden nederst.</summary>
    public void PlaceRate()
    {
        double top = SystemParameters.PrimaryScreenHeight * 0.42, step = _settings.RateHeight * _settings.RateZoom / 100.0 + 14;
        var (firstLeft, firstTop, firstZoom) = _settings.FirstLens;
        var (left0, top0) = _lens switch
        {
            Lens.PopStar => (_settings.PopLeft ?? _settings.StarSawLeft, _settings.PopTop ?? _settings.StarSawTop), Lens.GummyStar => (_settings.GummyLeft, _settings.GummyTop),
            Lens.Honey => (_settings.RateLeft, _settings.RateTop), Lens.Pollen => (_settings.PollenLeft, _settings.PollenTop),
            Lens.StarSaw => (_settings.StarSawLeft, _settings.StarSawTop), Lens.Coconut => (_settings.CoconutLeft, _settings.CoconutTop),
            Lens.Stinger => (_settings.StingerLeft, _settings.StingerTop), Lens.Smoothie => (_settings.SmoothieLeft, _settings.SmoothieTop), Lens.Purple => (_settings.PurpleLeft, _settings.PurpleTop), _ => (_settings.FieldBoostLeft, _settings.FieldBoostTop)
        };
        // De to drikke står til højre for Field Boost.
        double Card(int percent) => 1.2 * RowIcon.Size * percent / 100.0 + 18;
        double after = _lens == Lens.Smoothie ? Card(_settings.FieldBoostZoom) : _lens == Lens.Purple ? Card(_settings.FieldBoostZoom) + Card(_settings.SmoothieZoom) : 0;
        double left = _lens switch { Lens.Coconut => 38 + CounterRow.LensWidth * firstZoom / 100.0, Lens.GummyStar => 52 + CounterRow.LensWidth * (firstZoom + _settings.CoconutZoom) / 100.0, Lens.FieldBoost or Lens.Smoothie or Lens.Purple => 24 + Card(_settings.StingerZoom) + after, _ => 24 };
        // Har man selv flyttet de to runde tællere, hører Stinger og Field Boost til på hver sin side af dem.
        if (IsIcon && _settings is { CoconutLeft: { } cx, CoconutTop: { } cy } && firstLeft is { } sx && firstTop is { } sy)
        {
            bool first = cx <= sx, stinger = _lens == Lens.Stinger; var (w, h) = Size0();
            var (lx, ly, lz) = first ? (cx, cy, _settings.CoconutZoom) : (sx, sy, firstZoom); var (rx, ry, rz) = first ? (sx, sy, firstZoom) : (cx, cy, _settings.CoconutZoom);
            Place(left0, top0, stinger ? lx - w - 12 : rx + CounterRow.LensWidth * rz / 100.0 + 12 + after, stinger ? ly + CounterRow.LensHeight * lz / 100.0 - h : ry + CounterRow.LensHeight * rz / 100.0 - h);
            return;
        }
        Place(left0, top0, left, top + step * (_lens == Lens.Honey ? 0 : _lens == Lens.Pollen ? 1 : 2) + (IsIcon ? CounterRow.LensHeight * Math.Max(firstZoom, _settings.CoconutZoom) / 100.0 + 14 : 0));
    }

    protected override void Moved(double left, double top)
    {
        switch (_lens)
        {
            case Lens.Honey: _settings.RateLeft = left; _settings.RateTop = top; break;
            case Lens.Pollen: _settings.PollenLeft = left; _settings.PollenTop = top; break;
            case Lens.StarSaw: _settings.StarSawLeft = left; _settings.StarSawTop = top; break;
            case Lens.PopStar: _settings.PopLeft = left; _settings.PopTop = top; break;
            case Lens.GummyStar: _settings.GummyLeft = left; _settings.GummyTop = top; break;
            case Lens.Coconut: _settings.CoconutLeft = left; _settings.CoconutTop = top; break;
            case Lens.Stinger: _settings.StingerLeft = left; _settings.StingerTop = top; break;
            case Lens.Smoothie: _settings.SmoothieLeft = left; _settings.SmoothieTop = top; break;
            case Lens.Purple: _settings.PurpleLeft = left; _settings.PurpleTop = top; break;
            default: _settings.FieldBoostLeft = left; _settings.FieldBoostTop = top; break;
        }
    }

    /// <summary>Hvilket ikon hører til, og hvor længe varer det?</summary>
    internal static (string Kind, double Full) Buff(Lens lens) => lens switch { Lens.Stinger => (RowIcons.Stinger, 30), Lens.Smoothie => (RowIcons.Smoothie, 1200), Lens.Purple => (RowIcons.Purple, 900), _ => (RowIcons.Boost, 900) };

    /// <summary>Stinger, field boost og de to drikke. Mens man flytter ting, vises et eksempel, så man kan se, hvor stort det er.</summary>
    internal void RenderIcon(IconNow? n, double now, bool roblox)
    {
        if (n is not null && (now - n.Time > 1.2 || n.Left(now) <= 0)) n = null;
        if (n is null && Moving) { var (kind, full) = Buff(_lens); n = new IconNow(_name, RowIcons.All(kind)[0], full * 0.7, full, null, true, now); }
        bool show = On && n is not null && (Moving || (_settings.ShowOverlay && _settings.ShowRate && roblox));
        if (show)
        {
            var (w, h) = Size0(); var box = (FrameworkElement)_card!.Parent; if (box.Width != w || box.Height != h) { box.Width = w; box.Height = h; }
            Opacity = _settings.Opacity;
            _card.Show(n!, now, !IsVisible, _settings.RateSharp);
        }
        Appear(show);
    }

    /// <summary>Ringen om Star Saw, Pop Star eller Gummy Star: hvor længe varer den endnu? null, når den ikke er i gang.</summary>
    internal void RenderSaw(double? left, double now)
    {
        double all = _lens is Lens.PopStar or Lens.GummyStar ? Catalog.PopStar.Duration : SawTimer.Duration; // de to stjerner varer lige længe
        bool on = left is > 0;
        foreach (var v in _saw) { var want = on ? Visibility.Visible : Visibility.Collapsed; if (v.Visibility != want) v.Visibility = want; if (v.Width != _image.Width) v.Width = _image.Width; if (v.Height != _image.Height) v.Height = _image.Height; }
        if (!on) return;
        _sawTime!.Text = IconCard.Text(left, all, true);
        _sawRing!.Set(Math.Clamp(left!.Value / all, 0, 1), left < 5 && (int)(now * 5) % 2 == 0 ? Brushes.White : SawColor);
    }

    internal void Render(ZoomPicture? picture, double now, bool roblox)
    {
        // Er feltet aldrig set, er der ikke noget at vise. Så er vinduet væk, undtagen når det skal flyttes.
        (_now, _nowAt) = (now, Stopwatch.GetTimestamp());
        bool show = On && (Moving || (_settings.ShowOverlay && _settings.ShowRate && roblox && picture is not null));
        if (show)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            var (width, height) = Size0();
            int w = Math.Max(1, (int)Math.Round(width * dpi.DpiScaleX)), h = Math.Max(1, (int)Math.Round(height * dpi.DpiScaleY));
            if (_image.Width != w / dpi.DpiScaleX || _image.Height != h / dpi.DpiScaleY)
            {
                _image.Width = _note.MaxWidth = w / dpi.DpiScaleX; _image.Height = h / dpi.DpiScaleY;
                // Billedet rundes sammen med rammen, ellers stikker hjørnerne ud.
                double r = Math.Min(Round - Edge, Math.Min(_image.Width, _image.Height) / 2);
                var clip = new RectangleGeometry(new Rect(0, 0, _image.Width, _image.Height), r, r); clip.Freeze();
                _image.Clip = IsCounter ? null : clip;
            }
            Opacity = _settings.Opacity;
            bool fresh = picture is not null && now - picture.Time < 1.5;
            _image.Opacity = fresh ? 1 : 0.45;
            _note.Text = Moving && !fresh ? _name : "";
            Draw(picture, w, h, now);
        }
        Appear(show);
    }

    private double _now; private long _nowAt;
    private double Now => _now + Stopwatch.GetElapsedTime(_nowAt).TotalSeconds;
    // En tæller viser de samme få billeder igen og igen (1, 2, 3 ...). Har AI'en lavet et før, vises det med det samme.
    private readonly List<(ZoomPicture Picture, int Number, int[] Sharp)> _known = [];
    private int? _number;

    private void Put(int[] px, int bw, int bh)
    {
        if (_bitmap is null || _bitmap.PixelWidth != bw || _bitmap.PixelHeight != bh) _image.Source = _bitmap = new WriteableBitmap(bw, bh, 96, 96, PixelFormats.Pbgra32, null);
        _bitmap.WritePixels(new Int32Rect(0, 0, bw, bh), px, bw * 4, 0);
        if (_shown is not null) { DelaySum += Now - _shown.Time; DelayCount++; }
    }

    private void Finish()
    {
        if (_work is not { IsCompleted: true } work) return;
        _work = null;
        if (!work.IsCompletedSuccessfully) return;
        var (px, bw, bh) = work.Result;
        Put(px, bw, bh);
        if (!IsCounter || _shownSize != (-1, -1) || _shown is null || _number is not { } n) return;
        if (_known.Count >= 60) _known.RemoveAt(0);
        _known.Add((_shown, n, px));
    }

    /// <summary>Forstørrelsen regnes i baggrunden, og kun når der er noget nyt at vise. Den vises i samme øjeblik, den er færdig.</summary>
    private void Draw(ZoomPicture? picture, int w, int h, double now)
    {
        Finish();
        bool sharp = _settings.RateSharp && picture is not { Full: true }, round = IsCounter;
        if (_work is not null || picture is null || picture == _shown || now - _shownAt < (round ? 0.015 : sharp ? 0.45 : 0.2)) return;
        var size = sharp ? (-1, -1) : (w, h); // AI'en laver altid fire gange størrelsen, og Windows skalerer ned
        int? number = round ? RoundCut.Number(picture) : null;
        if (_shownSize == size && _shown is not null && _shown.Pixels.Length == picture.Pixels.Length)
        {
            if (round ? (number is null || number == _number) && !RoundCut.Changed(picture, _shown) : _shown.Pixels.AsSpan().SequenceEqual(picture.Pixels)) return;
        }
        _shown = picture; _shownSize = size; _shownAt = now; _number = number;
        if (round && sharp && number is { } n)
            foreach (var (was, same, ready) in _known)
                if (same == n && !RoundCut.Changed(picture, was)) { Put(ready, picture.Width * Upscaler.Scale, picture.Height * Upscaler.Scale); return; }
        bool live = !round;
        _work = (live ? QuietWorker.Fields : QuietWorker.Small).Run(() =>
        {
            int k = Upscaler.Scale, bw = sharp || round ? picture.Width * k : w, bh = sharp || round ? picture.Height * k : h;
            var px = !sharp ? picture.Enlarge(bw, bh) : live ? _live.Update(picture) : Upscaler.Enlarge(picture.Pixels, picture.Width, picture.Height);
            if (round) RoundCut.Apply(picture, px, k);
            return (px, bw, bh);
        });
        _work.ContinueWith(_ => Dispatcher.BeginInvoke(DispatcherPriority.Render, Finish), TaskScheduler.Default);
    }

    /// <summary>Til test: vent på det næste billede.</summary>
    internal Task Drawing => _work ?? Task.CompletedTask;
}

/// <summary>Styrer vinduerne og stemmen og fodrer dem med aflæsninger (eller demo-tal).</summary>
public sealed class Overlay
{
    private readonly Settings _settings;
    private readonly BuffReader _reader;
    private readonly TilesWindow _tiles;
    private readonly SignalWindow _signal;
    private readonly BoostWindow _boost;
    private readonly StingerMacroWindow _stingerSign;
    private readonly TimerWindow _timers;
    private readonly LootWindow _wax, _macro;
    private readonly RateWindow[] _lenses;
    private readonly Announcer _announcer; private readonly RoundAlarm _rounds = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastTop;

    public Overlay(Settings settings, BuffReader reader)
    {
        _settings = settings; _reader = reader;
        _tiles = new TilesWindow(settings); _signal = new SignalWindow(settings); _boost = new BoostWindow(settings); _stingerSign = new StingerMacroWindow(settings); _timers = new TimerWindow(settings); _wax = new LootWindow(settings, false); _macro = new LootWindow(settings, true); _lenses = Enum.GetValues<Lens>().Select(l => new RateWindow(settings, l)).ToArray();
        Speaker = new Speaker(settings); _announcer = new Announcer(settings, Speaker.Say);
        var tick = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        // Lupperne følger med hver gang. Fliserne skifter højst ti gange i sekundet, for at tegne dem koster mest.
        int turn = 0;
        // Er spillet lukket, er der intet at følge, og så er to gange i sekundet nok.
        tick.Tick += (_, _) => { bool idle = !_settings.Demo && !_reader.RobloxFound; if (++turn % (idle ? 15 : 3) == 0) Refresh(); else if (!idle) RefreshLenses(); };
        tick.Start();
        reader.LoadIcons();
        // Bliver en skærm slukket eller tændt, skal alt stå et sted, hvor det kan ses. De gemte pladser ændres ikke.
        var ui = Dispatcher.CurrentDispatcher; Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => ui.BeginInvoke(PlaceAll);
        // Er der et nyt tal i en af cirklerne, vises det straks og ikke først ved næste tick.
        int waiting = 0; var dispatcher = Dispatcher.CurrentDispatcher;
        reader.CountersRead += () =>
        {
            if (System.Threading.Interlocked.Exchange(ref waiting, 1) == 0)
                dispatcher.BeginInvoke(DispatcherPriority.Render, () => { waiting = 0; foreach (var l in _lenses) if (l.Lens is Lens.StarSaw or Lens.Coconut or Lens.PopStar or Lens.GummyStar) Show(l); });
        };
    }

    public Speaker Speaker { get; }

    /// <summary>Trykker på Stinger-slottet med faste mellemrum, når brugeren har tændt den. I test kan den aldrig trykke.</summary>
    /// <summary>De to Hotbar macroer. De deles om turen, så der aldrig bliver trykket to steder på samme tid.</summary>
    public StingerMacro[] Macros { get; } = NewMacros();
    private static StingerMacro[] NewMacros() { var turns = new StingerMacro.Turns(); return [.. Enumerable.Range(0, StingerMacro.Macros).Select(_ => Settings.TestMode ? new StingerMacro(() => false, _ => { }, turns: turns) : new StingerMacro(turns: turns))]; }

    /// <summary>De boosts, der er målt.</summary>
    public BoostLog Boosts { get; } = new();

    /// <summary>Starter et boost eller stopper det, der er i gang.</summary>
    public void ToggleBoost()
    {
        if (!_reader.Meter.Running) _reader.Meter.Start(_reader.Now);
        // Blev der slet ikke set honning, er der intet at gemme.
        else if (_reader.Meter.Stop(_reader.Now) is { Start: not null } run) Boosts.Add(run);
        Refresh();
    }

    public bool Moving { set { foreach (var w in Floating) w.Moving = value; Refresh(); } }

    private FloatingWindow[] Floating => [_tiles, .. _tiles.Loose, _signal, _boost, _stingerSign, _timers, _wax, _macro, .. _lenses];
    internal IEnumerable<Window> Windows => Floating;

    public Snapshot Current() => _settings.Demo ? Demo(_clock.Elapsed.TotalSeconds, _settings.Hive, _settings.Others) : _reader.Current();

    /// <summary>Samler alle fliserne i gruppen igen.</summary>
    public void Regroup() { _settings.TilePlaces.Clear(); Refresh(); }

    public void TestSignal() { _signal.Test(_clock.Elapsed.TotalSeconds); Refresh(); }

    public void ResetPlaces()
    {
        _settings.SignalLeft = _settings.SignalTop = _settings.LineupLeft = _settings.LineupTop = null;
        _settings.TilePlaces.Clear();
        _settings.TilesLeft = _settings.TilesTop = _settings.BannerLeft = _settings.BannerTop = _settings.RateLeft = _settings.RateTop = _settings.PollenLeft = _settings.PollenTop =
            _settings.GummyLeft = _settings.GummyTop = _settings.PopLeft = _settings.PopTop = _settings.StarSawLeft = _settings.StarSawTop = _settings.CoconutLeft = _settings.CoconutTop =
            _settings.WaxLeft = _settings.WaxTop = _settings.MacroLeft = _settings.MacroTop = _settings.BoostLeft = _settings.BoostTop = _settings.AutoStingerLeft = _settings.AutoStingerTop = _settings.TimerLeft = _settings.TimerTop = _settings.StingerLeft = _settings.StingerTop = _settings.FieldBoostLeft = _settings.FieldBoostTop = _settings.SmoothieLeft = _settings.SmoothieTop = _settings.PurpleLeft = _settings.PurpleTop = null;
        PlaceAll();
    }

    /// <summary>Flytter alle vinduer derhen, hvor indstillingerne siger. Bruges også, når der skiftes profil.</summary>
    public void PlaceAll() { _spread = ""; _tiles.PlaceTiles(); _signal.Center(); _boost.PlaceBoost(); _stingerSign.PlaceSign(); _timers.PlaceTimers(); _wax.PlaceLoot(); _macro.PlaceLoot(); foreach (var l in _lenses) l.PlaceRate(); }

    public void Refresh()
    {
        double now = _clock.Elapsed.TotalSeconds;
        _reader.Hive = _settings.Hive; if (!_settings.Others.SetEquals(_reader.Others)) _reader.Others = [.. _settings.Others]; Catalog.UseTimes(_settings.BuffTimes);
        var snap = Current(); _popStar = snap[Catalog.StarOf(_settings.Hive)]; _popEnd = now + _popStar.Seconds;
        if (_settings.White && _popStar is { Active: true, Timed: true }) _gummyBack = _popEnd + 60 - Catalog.GummyStar.Duration;
        _tiles.GummyWait = _settings.White && _gummyBack > now ? _gummyBack - now : null;
        _tiles.Update(snap);
        _signal.Update(snap, now, _settings.Demo ? null : _reader.XFlameGone); _boost.Update(_reader.Meter, _reader.Now); _stingerSign.Update(Macros); _timers.Update(_reader.Timers, _reader.RobloxFound); _wax.Update(_reader.Loot, _reader.RobloxFound); _macro.Update(_reader.Resources, _reader.RobloxFound); OwnWindows(); // straks, så Apollos egne skilte aldrig bliver læst som en del af spillet
        var spec = new ZoomSpec(_settings.RateWidth, _settings.RateHeight, _settings.RateMoveX, _settings.RateMoveY);
        if (_reader.Zoom != spec) _reader.Zoom = spec;
        _reader.WatchCounters = _settings is { ShowOverlay: true, ShowRate: true } && ((_settings.Blue ? _settings.ShowPop : _settings.ShowStarSaw) || _settings.ShowCoconut || (_settings.White && _settings.ShowGummy));
        _reader.WatchIcons = _settings is { ShowOverlay: true, ShowRate: true } && (_settings.ShowStinger || _settings.ShowFieldBoost || _settings.ShowSmoothie || _settings.ShowPurple); _reader.WatchDrinks = _settings.ShowSmoothie || _settings.ShowPurple;
        if (!_settings.BoostFields.SetEquals(_reader.BoostFields)) _reader.BoostFields = _settings.BoostFields.ToArray();
        _reader.WatchLoot = _settings.TrackWax; _reader.WatchMacro = _settings.TrackMacro; _reader.WatchTimers = _settings.ShowTimers;
        _reader.WatchRound = _settings is { ShowIncoming: true, SignalCog: true } || _settings is { Voice: true, VoiceCog: true }; Round(_reader.Round, now);
        RefreshLenses();
        _announcer.Update(snap, now, _settings.Demo ? null : _reader.XFlameGone);
        Spread(); OwnWindows();
        if (now - _lastTop > 2) { _lastTop = now; foreach (var w in Floating) w.KeepOnTop(); }
    }

    /// <summary>Runden i Robo Bear Challenge. Er den ny, og kan der komme en Golden Cogmower i den, siger stemmen til én gang, og beskeden står der, til runden er slut.</summary>
    internal void Round(int? round, double now) { bool begins = _rounds.Begins(round); _signal.CogRound(round, begins, now); if (begins) _announcer.CogRound(); }

    private string _spread = "";
    /// <summary>Vinduer, brugeren ikke selv har flyttet, må ikke ligge oven i de andre. Ses kun efter, når et vindue kommer, går eller skifter størrelse.</summary>
    private void Spread()
    {
        if (FloatingWindow.OffScreen) return;
        var all = Floating.Where(w => w != _signal && w.IsVisible).Select(w => (Window: w, Area: w.ScreenArea())).Where(w => w.Area is not null).Select(w => (w.Window, Area: w.Area!.Value)).ToArray();
        if (all.Any(w => w.Window.Dragging)) return;
        string now = string.Join("|", all.Select(w => $"{w.Window.Title}{w.Area.Width}x{w.Area.Height}{(w.Window.Yields ? "y" : "")}")); if (now == _spread) return; _spread = now;
        var taken = all.Where(w => !w.Window.Yields).Select(w => w.Area).ToList(); var screens = FloatingWindow.Screens();
        foreach (var (window, area) in all.Where(w => w.Window.Yields))
        {
            var to = Spots.Find(area, window.Wish, taken, screens, FloatingWindow.PixelScale); if (to != area.Location) window.MoveTo(to.X, to.Y);
            taken.Add(new D.Rectangle(to, area.Size));
        }
    }

    private void OwnWindows() => _reader.SetOwnWindows(Floating.Select(w => w.ScreenArea()).OfType<D.Rectangle>().ToArray());

    /// <summary>Som den blev læst sidst, så ringen ikke skal læse alle buffs igen, hver gang den tegnes.</summary>
    private BuffState _popStar = BuffState.Off; private double _popEnd, _gummyBack = double.NegativeInfinity;

    private void RefreshLenses() { foreach (var l in _lenses) Show(l); }

    private void Show(RateWindow l)
    {
        double now = _reader.Now;
        if (RateWindow.IsRowIcon(l.Lens)) l.RenderIcon(_settings.Demo ? DemoIcon(l.Lens, _clock.Elapsed.TotalSeconds, now) : l.Lens switch { Lens.Stinger => _reader.Stinger, Lens.Smoothie => _reader.Smoothie, Lens.Purple => _reader.Purple, _ => _reader.FieldBoost }, now, _settings.Demo || _reader.RobloxFound);
        else l.Render(l.Lens switch { Lens.Honey => _reader.Honey, Lens.Pollen => _reader.Pollen, Lens.StarSaw => _reader.StarSaw, Lens.PopStar => _reader.Pop, Lens.GummyStar => _reader.Gummy, _ => _reader.Coconut }, now, _reader.RobloxFound);
        if (l.Lens == Lens.StarSaw) l.RenderSaw(_settings.Demo ? 30 - _clock.Elapsed.TotalSeconds % 36 : _reader.SawEnd - now, now);
        if (l.Lens is Lens.PopStar or Lens.GummyStar) l.RenderSaw(_popStar is { Active: true, Timed: true } ? _popEnd - _clock.Elapsed.TotalSeconds : null, now);
    }

    /// <summary>I demoen kommer Stinger igen og igen, og boostet skifter field.</summary>
    private IconNow? DemoIcon(Lens lens, double t, double now)
    {
        if (lens == Lens.Stinger) { double s = 30 - t % 33; return s > 0 ? new IconNow("Stinger", RowIcons.All(RowIcons.Stinger)[0], s, 30, null, true, now) : null; }
        if (lens is Lens.Smoothie or Lens.Purple) { var (kind, full) = RateWindow.Buff(lens); var drink = RowIcons.All(kind)[0]; return new IconNow(drink.Name, drink, full - (t * 5 + (lens == Lens.Purple ? 200 : 60)) % full, full, null, true, now); }
        var all = RowIcons.All(RowIcons.Boost); int round = (int)(t / 20); var mine = all.Where(i => _settings.BoostFields.Contains(i.Name)).ToArray(); var icon = mine.Length > 0 ? mine[round % mine.Length] : all[(round * 5 + 10) % 18];
        return new IconNow(icon.Name, icon, 900 - t % 20 * 45, 900, 1 + round % 4, true, now);
    }

    /// <summary>Opdigtede tal, så man kan indstille fliserne uden at spille.</summary>
    private static Snapshot Demo(double t, string hive, IReadOnlyCollection<string> others)
    {
        BuffState Run(double duration, int stacks, double offset)
        {
            double left = duration - (t + offset) % (duration * 1.15);
            return left <= 0 ? BuffState.Off : new BuffState(true, stacks, left, left / duration);
        }
        var buffs = new Dictionary<string, BuffState>
        {
            ["precision"] = Run(60, 10, 38), ["mark"] = new(true, 3, 0, 1, false), ["star"] = Run(45, 20 + (int)(t * 2) % 90, 33), ["inspire"] = Run(5, 2 + (int)(t / 5.75) % 3, 1), ["babylove"] = Run(30, 1, 20),
            ["haste"] = Run(20, 10, 5), ["melody"] = Run(30, 1, 31), ["focus"] = Run(20, 1 + (int)(t / 2) % 10, 3), ["redboost"] = Run(15, 4, 2),
            ["flameheat"] = Run(20, 1, 9), ["darkheat"] = new(true, 1 + (int)(t / 3) % 12, 0, 1, false), ["flamefuel"] = Run(15, 1, 7), ["rage"] = Run(45, 2, 15),
            ["pollenmark"] = new(true, 3, 0, 1, false), ["honeymark"] = new(true, 1, 0, 1, false), ["blackbear"] = Run(30, 1, 8), ["brownbear"] = Run(30, 1, 27), ["pandabear"] = Run(30, 1, 16), ["polar"] = Run(30, 1, 12), ["motherbear"] = Run(30, 1, 22), ["sciencebear"] = Run(30, 1, 4), ["corruption"] = new(true, 11, 0, 1, false),
            ["popstar"] = Run(45, 20 + (int)(t * 2) % 90, 33), ["gummystar"] = Run(45, 5 + (int)(t * 2) % 90, 33), ["gummyball"] = Run(12, 60 + (int)(t * 40) % 940, 4), ["gummycombo"] = Run(8, 30 + (int)(t * 55) % 970, 6), ["whiteboost"] = Run(15, 1 + (int)(t / 3) % 10, 1), ["coconutcombo"] = new(true, 1 + (int)(t * 2) % 100, 0, 1, false), ["cloudboost"] = Run(8, 1, 3), ["stinger"] = Run(30, 1, 11), ["whitepetal"] = new(true, 1 + (int)(t / 2) % 30, 0, 1, false), ["blackpetal"] = new(true, 1 + (int)(t / 4) % 9, 0, 1, false), ["guidingstar"] = new(true, 1, 0, 1, false), ["blueboost"] = Run(15, 1 + (int)(t / 2) % 10, 2), ["bloat"] = new(true, 1, 0, 0.2 + t % 60 / 80, false), ["aura"] = new(true, 1 + (int)(t / 3) % 10, 0, 1, false), ["blessing"] = new(true, 40 + (int)(t / 6) % 20, 0, 1, false), ["tide"] = new(true, 1, 0, 1, false)
        };
        foreach (var b in Catalog.Buffs) if (!Catalog.Fits(b.Hive, hive) && !others.Contains(b.Id)) buffs.Remove(b.Id);
        var counters = new Dictionary<string, int?>
        {
            ["pop"] = (int)(t * 2 + 10) % 31, ["bubblebombs"] = (int)(t * 1.5) % 26, ["drain"] = (int)(t * 1.2 + 5) % 31, ["coconut"] = (int)(t * 1.1 + 8) % 41,
            ["gummy"] = 75, ["gummymorph"] = (int)(t * 2 + 6) % 31, ["starsaw"] = (int)(t / 4) % 3, ["inspirecoco"] = (int)(t / 2) % 5, ["petalstorm"] = (int)(t * 1.5) % 31,
            ["xflame"] = (int)(t * 1.5) % 26, ["scorch"] = (int)(t * 2 + 10) % 31,
        };
        foreach (string id in counters.Keys.ToArray()) if (!others.Contains(id) && !Catalog.CountersFor(hive).Any(c => c.Id == id) && !(id == "coconut" && hive == Catalog.Blue)) counters.Remove(id);
        return new Snapshot(buffs, counters, hive);
    }
}
