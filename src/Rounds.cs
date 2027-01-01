using System;
using System.Linq;
using System.Text.RegularExpressions;
using D = System.Drawing;

namespace BssOverlay;

/// <summary>
/// Læser, hvilken runde man er i i Robo Bear Challenge. Spillet viser den i et felt ved højre kant: en grøn bjælke med "Robo Bear Challenge"
/// og lige under den "ROUND:3  TIME:4:51". Feltet står ikke altid i samme højde, så der ledes efter bjælken.
/// </summary>
public sealed class RoundReader
{
    /// <summary>De runder, hvor der kan komme en Golden Cogmower (wikien): én i 3, 4 eller 6, én i 12, 14 eller 16 og én i 21 eller 22.</summary>
    public static readonly int[] Cogmower = [3, 4, 6, 12, 14, 16, 21, 22];
    /// <summary>Der er aldrig flere runder end det her i spillet.</summary>
    public const int Last = 25;
    private const int Wide = 240, MinHigh = 32, MaxHigh = 54;
    private static readonly Regex Text = new(@"OUND\s*[:;.,]?\s*([0-9OQDØIlSBZ](?: ?[0-9OQDØIlSBZ])?)(?!\s*[0-9])", RegexOptions.CultureInvariant);

    private readonly BarText _ocr = new();
    public bool Works => _ocr.Works;
    internal Action<string>? Trace;

    /// <summary>Det stykke af spillet, der skal ses igennem.</summary>
    public static D.Rectangle Area(int width, int height)
    {
        int w = Math.Min(Wide, width), top = height / 5; return new D.Rectangle(width - w, top, w, height * 3 / 5);
    }

    /// <summary>Den grønne bjælke, eller null, når man ikke er i gang med en Robo Bear Challenge.</summary>
    public static D.Rectangle? Find(PixelImage img)
    {
        int right = img.Width - 10, left = img.Width - 214, run = 0; if (left < 0) return null;
        for (int y = 0; y <= img.Height; y++)
        {
            if (y < img.Height && Green(img, right, y) && Green(img, left, y)) { run++; continue; }
            if (run is >= MinHigh and <= MaxHigh)
            {
                // Over navnet er bjælken helt ren, så dér kan man se, hvor den begynder. Hele vejen over skal den være grøn; en mark med blomster er det ikke.
                int top = y - run, line = top + 4, x = left, clean = 0; while (x > 0 && Green(img, x - 1, line)) x--;
                for (int i = left; i < right; i++) if (Green(img, i, line)) clean++;
                if (clean >= (right - left) * 0.97) return new D.Rectangle(x, top, img.Width - x, run);
            }
            run = 0;
        }
        return null;

        static bool Green(PixelImage img, int x, int y) { var p = img[x, y]; return p.G > 140 && p.G - p.R > 60 && p.G - p.B > 60; }
    }

    /// <summary>Runden, når to uafhængige aflæsninger er enige. Ellers null.</summary>
    public int? Read(PixelImage img, D.Rectangle head)
    {
        int left = Math.Max(0, head.X - 2), right = head.X + head.Width * 47 / 100, top = head.Bottom + 3, bottom = Math.Min(img.Height, head.Bottom + 27); if (bottom - top < 18) return null;
        int middle = MessageBars.Mean(img, right - 2, (top + bottom) / 2); var bar = new Bar(left, top, right, bottom, middle);
        string first = _ocr.Read(img, bar), second = _ocr.Read(img, bar, 4); Trace?.Invoke(first + " | " + second);
        int? one = Number(first), two = Number(second); if (one is null != two is null) { string third = _ocr.Read(img, bar, 2); Trace?.Invoke(first + " | " + second + " | " + third); return Number(third) is { } three && three == (one ?? two) ? three : null; } return one == two ? one : null; // gik kun den ene galt, afgør en tredje det
    }

    internal static int? Number(string text)
    {
        if (Text.Match(text) is not { Success: true } m) return null;
        string digits = string.Concat(m.Groups[1].Value.Where(c => c != ' ').Select(c => c switch { 'O' or 'Q' or 'D' or 'Ø' => '0', 'I' or 'l' => '1', 'S' => '5', 'B' => '8', 'Z' => '2', _ => c }));
        return int.TryParse(digits, out int n) && n is >= 1 and <= Last ? n : null;
    }
}

/// <summary>Husker runden. En ny runde skal læses to gange, og et lavere tal fire gange, for så er et ciffer nok blevet væk. En aflæsning, der ikke lykkes, starter ikke forfra. Feltet kan være dækket et øjeblik, uden at runden bliver glemt, men er det helt væk, er runden slut.</summary>
public sealed class RoundMemory
{
    private const double Forget = 90, Gone = 8, Old = 15;
    private int? _next; private int _same; private double _seen = double.NegativeInfinity, _nextAt, _goneAt = double.NaN;
    public int? Round { get; private set; }

    public void Update(int? read, double now, bool gone = false)
    {
        if (!gone) _goneAt = double.NaN; else if (double.IsNaN(_goneAt)) _goneAt = now; if (now - _nextAt > Old) { _next = null; _same = 0; } if (read is null) { if (now - _seen > Forget || now - _goneAt >= Gone) { Round = _next = null; _same = 0; } return; }
        _same = read == _next ? _same + 1 : 1; _next = read; _nextAt = now;
        if (read == Round || _same >= (read < Round ? 4 : 2)) { Round = read; _seen = now; }
    }
}

/// <summary>Siger til én gang, når der begynder en runde, hvor der kan komme en Golden Cogmower.</summary>
public sealed class RoundAlarm
{
    private int? _last;
    public bool Begins(int? round)
    {
        if (round is null) return false; // kommer feltet igen i samme runde, siges der ikke til en gang til
        if (round == _last) return false;
        _last = round; return RoundReader.Cogmower.Contains(round.Value);
    }
}
