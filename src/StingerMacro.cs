using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BssOverlay;

/// <summary>
/// Hotbar macro: trykker på de slots, brugeren har valgt (tænkt til Stingers), hver gang der er gået så mange sekunder, som brugeren har valgt. Hvert slot har sin egen tid.
/// Det er det eneste sted, Apollo trykker af sig selv. Den er altid slukket, når Apollo åbner, og skal startes af brugeren.
/// Den trykker kun på tasterne 1-7, én ad gangen, og kun mens Roblox er det forreste vindue.
/// Der er to af dem, som kan køre hver for sig eller på samme tid. De deles om at komme til, så de aldrig trykker oven i hinanden.
/// </summary>
public sealed class StingerMacro : IDisposable
{
    /// <summary>Så mange macroer er der.</summary>
    public const int Macros = 2;
    public const int Slots = 7, Shortest = 1, Longest = 1800;
    /// <summary>De tider, skyderen kan vælge: hvert sekund i starten, og så større og større trin op til en halv time.</summary>
    public static readonly int[] Times = [.. System.Linq.Enumerable.Range(1, 30), 35, 40, 45, 50, 55, 60, 75, 90, 105, 120, 150, 180, 240, 300, 420, 600, 900, 1200, 1800];
    /// <summary>Så langt er der mindst mellem to tryk, så spillet når at se dem begge.</summary>
    internal const double Between = 0.3;
    /// <summary>"10 sec" eller "2.5 min".</summary>
    internal static string Say(int seconds) => seconds < 120 ? $"{seconds} sec" : (seconds / 60.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " min";
    /// <summary>Det trin på skyderen, der er tættest på.</summary>
    internal static int Nearest(int seconds) { int best = 0; for (int i = 1; i < Times.Length; i++) if (Math.Abs(Times[i] - seconds) < Math.Abs(Times[best] - seconds)) best = i; return best; }
    /// <summary>Så længe skal spillet have været fremme, før der trykkes, så et hurtigt skift mellem vinduer ikke giver et tryk.</summary>
    internal const double Settle = 0.5;
    /// <summary>Har spillet været væk så længe, slukker den, så den ikke er glemt og tændt næste gang.</summary>
    internal const double GiveUp = 300;

    private readonly object _lock = new();
    // Samme ur til dem alle, så de kan holde afstand til hinanden.
    private static readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Turns _turns;
    private readonly Func<bool> _inGame;
    private readonly Action<int> _press;
    private readonly Thread? _thread;
    private volatile bool _stop;
    private bool _on; private int _count;
    // Nul er: slottet bruges ikke.
    private readonly int[] _every = new int[Slots];
    private readonly double[] _pressed = [.. System.Linq.Enumerable.Repeat(double.NegativeInfinity, Slots)];
    private double _front = double.NaN, _away = double.NaN, _refused = double.NegativeInfinity;

    /// <param name="inGame">Er spillet det forreste vindue?</param>
    /// <param name="press">Tryk på slottet. Kan skiftes ud i test.</param>
    /// <param name="run">Falsk i test, hvor uret styres udefra.</param>
    /// <param name="turns">Den tur, macroerne deles om. Uden den er macroen alene.</param>
    public StingerMacro(Func<bool>? inGame = null, Action<int>? press = null, bool run = true, Turns? turns = null)
    {
        _turns = turns ?? new(); _inGame = inGame ?? CameraTurn.RobloxInFront; _press = press ?? Press;
        if (!run) return;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Hotbar macro" };
        _thread.Start();
    }

    /// <summary>Hvis tur er det til at trykke? Der er altid lidt tid mellem to tryk, og den macro, der har ventet længst, kommer først.</summary>
    public sealed class Turns
    {
        private readonly object _lock = new(); private double _last = double.NegativeInfinity;
        private readonly System.Collections.Generic.Dictionary<StingerMacro, (double At, double Late)> _waiting = [];
        /// <summary>Må den trykke nu? Kan den ikke komme til, bliver det husket, så den anden ikke tager alle turene.</summary>
        internal bool Take(StingerMacro who, double now, double late)
        {
            lock (_lock)
            {
                bool first = true; foreach (var (other, w) in _waiting) if (other != who && now - w.At is >= 0 and < 0.25 && w.Late > late) first = false;
                if (now - _last < Between || !first) { _waiting[who] = (now, late); return false; }
                _waiting.Remove(who); _last = now; return true;
            }
        }
        internal void Leave(StingerMacro who) { lock (_lock) _waiting.Remove(who); }
    }

    public bool On { get { lock (_lock) return _on; } }
    /// <summary>Hvor mange gange der er trykket, siden den blev startet.</summary>
    public int Count { get { lock (_lock) return _count; } }
    /// <summary>Tændt, men spillet er ikke fremme.</summary>
    public bool Waiting { get { lock (_lock) return _on && double.IsNaN(_front); } }
    /// <summary>Brugeren prøvede lige at starte den uden at have valgt et slot.</summary>
    public bool NeedsSlot { get { lock (_lock) return _clock.Elapsed.TotalSeconds - _refused < 4; } }
    /// <summary>Sekunder til næste tryk.</summary>
    public double Left => LeftAt(_clock.Elapsed.TotalSeconds);
    internal double LeftAt(double now) => NextAt(now).Left;
    /// <summary>Det slot, der er det næste, og hvor længe der er til.</summary>
    public (int Slot, double Left) Next => NextAt(_clock.Elapsed.TotalSeconds);
    internal (int Slot, double Left) NextAt(double now)
    {
        lock (_lock)
        {
            int slot = 0; double least = double.PositiveInfinity;
            for (int i = 0; i < Slots; i++) if (_every[i] > 0 && _pressed[i] + _every[i] - now is var left && left < least) (slot, least) = (i + 1, left);
            return slot == 0 ? (0, 0) : (slot, Math.Clamp(least, 0, _every[slot - 1]));
        }
    }
    /// <summary>Hvor mange slots der trykkes på.</summary>
    public int Used { get { lock (_lock) { int n = 0; foreach (int e in _every) if (e > 0) n++; return n; } } }

    /// <param name="slots">De valgte slots, 1-7.</param>
    /// <param name="every">Sekunder for hvert af de syv slots.</param>
    public void Use(System.Collections.Generic.IReadOnlyCollection<int> slots, int[] every)
    {
        lock (_lock)
        {
            bool any = false;
            for (int i = 0; i < Slots; i++) { bool use = System.Linq.Enumerable.Contains(slots, i + 1); any |= use; _every[i] = use ? Math.Clamp(i < every.Length ? every[i] : 10, Shortest, Longest) : 0; }
            if (!any) _on = false;
        }
    }
    internal void Use(int slot, int every) => Use([slot], [.. System.Linq.Enumerable.Repeat(every, Slots)]);

    /// <summary>Tænd eller sluk. Det første tryk kommer med det samme, når spillet er fremme.</summary>
    public void Toggle()
    {
        lock (_lock)
        {
            if (_on) { _on = false; _turns.Leave(this); return; }
            if (System.Array.TrueForAll(_every, e => e == 0)) { _refused = _clock.Elapsed.TotalSeconds; return; }
            // Slukker og tænder man hurtigt, skal der stadig gå den valgte tid, så der ikke ryger en ekstra Stinger. Derfor bliver tiderne stående.
            _refused = double.NegativeInfinity; _on = true; _count = 0; _front = _away = double.NaN;
        }
    }

    /// <summary>Skal der trykkes nu? Hele reglen er her, så den kan testes uden at vente og uden at trykke.</summary>
    internal int Step(double now, bool inFront)
    {
        lock (_lock)
        {
            if (!_on) return 0;
            if (!inFront)
            {
                _turns.Leave(this);
                _front = double.NaN; if (double.IsNaN(_away)) _away = now;
                if (now - _away > GiveUp) _on = false;
                return 0;
            }
            _away = double.NaN; if (double.IsNaN(_front)) _front = now;
            // Var spillet væk, trykkes der én gang bagefter og ikke alle de gange, der blev sprunget over.
            if (now - _front < Settle) return 0;
            // Er flere klar på samme tid, kommer den, der har ventet længst. De andre følger lige efter.
            int slot = 0; double most = -1;
            for (int i = 0; i < Slots; i++) if (_every[i] > 0 && now - _pressed[i] - _every[i] is var late && late >= 0 && late > most) (slot, most) = (i + 1, late);
            if (slot == 0 || !_turns.Take(this, now, most)) return 0;
            _pressed[slot - 1] = now; _count++; return slot;
        }
    }

    private void Loop()
    {
        while (!_stop)
        {
            bool on = On;
            if (on && Step(_clock.Elapsed.TotalSeconds, _inGame()) is > 0 and var slot) _press(slot);
            Thread.Sleep(on ? 20 : 100);
        }
    }

    /// <summary>Taltasterne 1-7 over bogstaverne har numrene 2-8 på alle tastaturer.</summary>
    internal static int Scan(int slot) => slot + 1;
    private static void Press(int slot) => CameraTurn.PressScan(Scan(slot));

    public void Dispose() { lock (_lock) _on = false; _stop = true; _thread?.Join(600); }
}

/// <summary>Et lille skilt på skærmen, så man altid kan se, at Hotbar macro er tændt.</summary>
public sealed class StingerMacroWindow : FloatingWindow
{
    private readonly Settings _settings;
    private readonly Outlined[] _text = [.. System.Linq.Enumerable.Range(0, StingerMacro.Macros).Select(_ => new Outlined("", 20, FontWeights.Black))];

    public StingerMacroWindow(Settings settings)
    {
        _settings = settings; Title = "Apollo hotbar macro"; KeepInCorner();
        var lines = new StackPanel(); foreach (var line in _text) lines.Children.Add(line);
        Body = new Border { Child = lines, Padding = new Thickness(12, 6, 12, 5), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(3), BorderBrush = Theme.Accent, Background = Theme.TileBack };
        PlaceSign();
    }

    internal override bool Yields => _settings.AutoStingerLeft is null;
    public void PlaceSign() => Place(_settings.AutoStingerLeft, _settings.AutoStingerTop, 24, SystemParameters.PrimaryScreenHeight * 0.36);
    protected override void Moved(double left, double top) { _settings.AutoStingerLeft = left; _settings.AutoStingerTop = top; }

    internal static string Say(StingerMacro macro, int number) => $"Hotbar macro {number}" + (macro.NeedsSlot ? ": pick a slot in Apollo first" : !macro.On ? "" : macro.Waiting ? " paused" : $": slot {macro.Next.Slot} in {Short(macro.Next.Left)}");
    private static string Short(double seconds) { int s = (int)Math.Ceiling(seconds); return s < 100 ? s + "s" : $"{s / 60}:{s % 60:00}"; }

    /// <summary>En linje for hver af dem, der er tændt.</summary>
    public void Update(StingerMacro[] macros)
    {
        bool any = false;
        for (int i = 0; i < _text.Length; i++)
        {
            bool line = macros[i].On || macros[i].NeedsSlot; any |= line;
            bool example = !line && Moving;
            if (line || example) _text[i].Text = Say(macros[i], i + 1);
            _text[i].Visibility = line || example ? Visibility.Visible : Visibility.Collapsed;
        }
        bool show = Moving || any;
        Appear(show);
    }
}
