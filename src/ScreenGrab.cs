using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using D = System.Drawing;
using DI = System.Drawing.Imaging;

namespace BssOverlay;

/// <summary>Et udsnit af skærmen som rå pixels (0xAARRGGBB).</summary>
public sealed class PixelImage
{
    public int Width { get; }
    public int Height { get; }
    private readonly int[] _px;

    internal int[] Data => _px;
    public static PixelImage Of(int width, int height, int[] px) => new(width, height, px);
    private PixelImage(int width, int height, int[] px) { Width = width; Height = height; _px = px; }

    public (int R, int G, int B) this[int x, int y]
    {
        get { int p = _px[y * Width + x]; return ((p >> 16) & 255, (p >> 8) & 255, p & 255); }
    }

    /// <summary>En kopi, som ikke ændrer sig, når der tages et nyt skærmbillede.</summary>
    public PixelImage Copy() => new(Width, Height, (int[])_px.Clone());

    public ZoomPicture Cut(D.Rectangle r, double time)
    {
        var part = new int[r.Width * r.Height];
        for (int y = 0; y < r.Height; y++) Array.Copy(_px, (r.Y + y) * Width + r.X, part, y * r.Width, r.Width);
        return new ZoomPicture(r.Width, r.Height, part, time);
    }

    public bool Contains(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    public static PixelImage From(D.Bitmap bmp)
    {
        var data = bmp.LockBits(new D.Rectangle(0, 0, bmp.Width, bmp.Height),
            DI.ImageLockMode.ReadOnly, DI.PixelFormat.Format32bppArgb);
        try
        {
            var px = new int[bmp.Width * bmp.Height];
            Marshal.Copy(data.Scan0, px, 0, px.Length);
            return new PixelImage(bmp.Width, bmp.Height, px);
        }
        finally { bmp.UnlockBits(data); }
    }
}

/// <summary>
/// Finder Roblox-vinduet og tager billeder af skærmen dér. Der læses kun færdige pixels fra skærmen;
/// programmet åbner aldrig selve Roblox-processen.
/// </summary>
public static class ScreenGrab
{
    /// <summary>Kun til måling: en optagelse i stedet for spillet, så to udgaver får præcis det samme arbejde. Skærmen læses stadig, for det koster også.</summary>
    internal static Func<D.Rectangle, int[]?>? Playback;
    /// <summary>Kun til test: læs det rigtige spil uden at gemme noget.</summary>
    internal static bool LiveTest;
    private static readonly D.Rectangle PlaybackArea = new(0, 0, 1920, 1009);
    internal static readonly System.Collections.Concurrent.ConcurrentDictionary<int, string> ThreadNames = new();
    /// <summary>Kun til måling: hvilken tråd laver hvad?</summary>
    internal static void Named(string name) => ThreadNames[GetCurrentThreadId()] = name;
    [DllImport("kernel32.dll")] private static extern int GetCurrentThreadId();

    public static IntPtr Foreground() => GetForegroundWindow();

    /// <summary>Er vinduet selve spillet?</summary>
    public static bool IsRoblox(IntPtr h)
    {
        GetWindowThreadProcessId(h, out uint pid);
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName.StartsWith("RobloxPlayer", StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }

    public static IntPtr FindRoblox()
    {
        if (Playback is not null) return 1;
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            var title = new StringBuilder(64);
            GetWindowText(h, title, title.Capacity);
            if (title.ToString() != "Roblox") return true;
            if (!IsRoblox(h)) return true;
            found = h;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    public static bool IsForeground(IntPtr h) => GetForegroundWindow() == h;

    // ---- Skærmskalering. Står Windows på fx 125 %, tegner Roblox alt 1,25 gange større. Resten af Apollo regner i spillets egne mål (100 %):
    // et område begynder ved vinduets hjørne i skærm-pixels, og alt derfra er i spillets mål. Kun her og i Grabber laves der om til rigtige skærm-pixels.
    private sealed record Scaled(int X, int Y, double K);
    private static volatile Scaled _view = new(0, 0, 1);
    private static double _forced; private static volatile bool _plain;
    /// <summary>Kun til test: lad, som om skærmen er skaleret så meget.</summary>
    internal static double Forced { get => _forced; set { _forced = value; _view = _view with { K = value > 0 ? value : 1 }; } }
    /// <summary>Hvor meget større spillet er tegnet end ved 100 %.</summary>
    public static double Zoom => _view.K;
    /// <summary>Rækken blev ikke fundet. Prøv, om spillet er tegnet uden skalering, eller med igen.</summary>
    public static void TryOther() => _plain = !_plain;
    /// <summary>Er der overhovedet to muligheder?</summary>
    public static bool MayBeScaled(IntPtr h) => Playback is null && h != IntPtr.Zero && GetDpiForWindow(h) > 97;
    internal static D.Rectangle Real(D.Rectangle r, int x, int y, double k) => k == 1 ? r : D.Rectangle.FromLTRB(x + (int)Math.Round((r.Left - x) * k), y + (int)Math.Round((r.Top - y) * k), x + (int)Math.Round((r.Right - x) * k), y + (int)Math.Round((r.Bottom - y) * k));
    private static D.Rectangle Real(D.Rectangle r) { var v = _view; return Real(r, v.X, v.Y, v.K); }
    /// <summary>Et område i skærm-pixels, set i spillets mål.</summary>
    public static D.Rectangle ToGame(D.Rectangle r) { var v = _view; return v.K == 1 ? r : Real(r, v.X, v.Y, 1 / v.K); }
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr h);

    /// <summary>Vinduets indre område: hjørnet i skærm-pixels og størrelsen i spillets mål, eller null hvis det er minimeret eller lukket.</summary>
    public static D.Rectangle? ClientArea(IntPtr h)
    {
        if (Playback is not null) return h == IntPtr.Zero ? null : PlaybackArea;
        if (h == IntPtr.Zero || IsIconic(h) || !GetClientRect(h, out var r)) return null;
        var p = new POINT();
        if (!ClientToScreen(h, ref p) || r.Right < 200 || r.Bottom < 150) return null;
        double k = _forced > 0 ? _forced : _plain ? 1 : Math.Max(1, GetDpiForWindow(h) / 96.0); if (k < 1.01) k = 1;
        var v = _view; if (v.X != p.X || v.Y != p.Y || v.K != k) _view = new(p.X, p.Y, k);
        return new D.Rectangle(p.X, p.Y, (int)(r.Right / k), (int)(r.Bottom / k));
    }

    /// <summary>Er toppen af Roblox (hvor buff-rækken er) fri for andre vinduer? Klik-igennem vinduer tæller ikke med.</summary>
    public static bool TopIsVisible(IntPtr h, D.Rectangle client) => TopCover(h, client) == IntPtr.Zero;

    /// <summary>Vinduet, der dækker toppen af Roblox, eller Zero.</summary>
    public static IntPtr TopCover(IntPtr h, D.Rectangle client)
    {
        if (Playback is not null) h = GetAncestor(WindowFromPoint(new POINT { X = client.X + 15, Y = client.Y + 76 }), 2);
        double k = _view.K;
        for (int x = 15; x < Math.Min(900, client.Width); x += 35)
        {
            var top = GetAncestor(WindowFromPoint(new POINT { X = client.X + (int)(x * k), Y = client.Y + (int)(76 * k) }), 2);
            if (top != h && top != IntPtr.Zero && Playback is null) return top;
        }
        return IntPtr.Zero;
    }

    /// <summary>Ligger der et andet vindue oven på området?</summary>
    public static bool IsCovered(IntPtr h, D.Rectangle r)
    {
        r = Real(r);
        foreach (int x in new[] { r.Left + 1, r.Left + r.Width / 2, r.Right - 2 })
            if (GetAncestor(WindowFromPoint(new POINT { X = x, Y = r.Top + r.Height / 2 }), 2) != h && Playback is null) return true;
        return false;
    }

    private static readonly WindowGrab Alone = new();
    /// <summary>Ligger der noget oven på stedet, og kan Windows i stedet give et billede af Roblox alene? Så læses der gennem det, der ligger oven på.</summary>
    public static bool SeesThrough(IntPtr h, D.Rectangle r) => Playback is null && WindowGrab.Supported && Overlapped(h, Real(r)) && Alone.Ready(h);

    private static readonly object AboveLock = new();
    private static D.Rectangle[] _above = [];
    private static IntPtr _aboveFor;
    private static long _aboveAt = long.MinValue / 2;
    /// <summary>Rører et vindue, der ligger over spillet, ved området? Også dem, man kan klikke igennem. Listen er højst et kvart sekund gammel.</summary>
    private static bool Overlapped(IntPtr h, D.Rectangle r)
    {
        lock (AboveLock)
        {
            if (_aboveFor != h || Environment.TickCount64 - _aboveAt > 250)
            {
                var all = new System.Collections.Generic.List<D.Rectangle>(); GetWindowRect(h, out var game);
                EnumWindows((w, _) =>
                {
                    if (w == h) return false; // resten ligger under spillet
                    if (!IsWindowVisible(w) || IsIconic(w) || !GetWindowRect(w, out var a) || a.Right - a.Left < 3 || a.Bottom - a.Top < 3) return true;
                    if (DwmGetWindowAttribute(w, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;
                    // Skærmkortets og Discords egne overlays er gennemsigtige vinduer hen over hele spillet. De er næsten altid tomme.
                    if ((GetWindowLong(w, -20) & 0x20) != 0 && a.Left <= game.Left + 8 && a.Top <= game.Top + 40 && a.Right >= game.Right - 8 && a.Bottom >= game.Bottom - 8) return true;
                    all.Add(D.Rectangle.FromLTRB(a.Left, a.Top, a.Right, a.Bottom)); return true;
                }, IntPtr.Zero);
                _above = [.. all]; _aboveFor = h; _aboveAt = Environment.TickCount64;
            }
            foreach (var a in _above) if (a.IntersectsWith(r)) return true;
            return false;
        }
    }

    public static bool IsOurs(IntPtr h)
    {
        GetWindowThreadProcessId(h, out uint pid);
        return pid == Environment.ProcessId;
    }

    public static D.Bitmap Capture(D.Rectangle area)
    {
        var bmp = new D.Bitmap(area.Width, area.Height, DI.PixelFormat.Format32bppArgb);
        try
        {
            using var g = D.Graphics.FromImage(bmp);
            g.CopyFromScreen(area.Location, D.Point.Empty, area.Size);
            if (Playback?.Invoke(area) is { } px)
            {
                var data = bmp.LockBits(new D.Rectangle(0, 0, area.Width, area.Height), DI.ImageLockMode.WriteOnly, DI.PixelFormat.Format32bppArgb);
                Marshal.Copy(px, 0, data.Scan0, px.Length); bmp.UnlockBits(data);
            }
            return bmp;
        }
        catch { bmp.Dispose(); throw; }
    }

    internal static void Shrink(int[] from, int fw, int fh, int[] to, int tw, int th)
    {
        var (sx, nx, wx) = Shares(fw, tw); var (sy, ny, wy) = Shares(fh, th);
        for (int y = 0; y < th; y++)
            for (int x = 0; x < tw; x++)
            {
                float r = 0, g = 0, b = 0;
                for (int j = 0; j < ny[y]; j++)
                {
                    int line = (sy[y] + j) * fw + sx[x]; float up = wy[y * 4 + j];
                    for (int i = 0; i < nx[x]; i++) { int p = from[line + i]; float k = up * wx[x * 4 + i]; r += ((p >> 16) & 255) * k; g += ((p >> 8) & 255) * k; b += (p & 255) * k; }
                }
                to[y * tw + x] = 255 << 24 | (int)(r + 0.5f) << 16 | (int)(g + 0.5f) << 8 | (int)(b + 0.5f);
            }
        // Hvilke gamle pixels hver ny dækker, og hvor meget af dem. Op til 300 % er det højst fire.
        static (int[] Start, int[] Count, float[] Share) Shares(int from, int to)
        {
            var start = new int[to]; var count = new int[to]; var share = new float[to * 4]; double k = from / (double)to;
            for (int i = 0; i < to; i++)
            {
                double a = i * k, b = Math.Min(from, (i + 1) * k); int first = (int)a; double sum = 0; start[i] = first;
                for (int j = 0; j < 4 && first + j < from && first + j < b - 1e-6; j++) { double part = Math.Min(b, first + j + 1) - Math.Max(a, first + j); share[i * 4 + j] = (float)part; sum += part; count[i]++; }
                for (int j = 0; j < count[i]; j++) share[i * 4 + j] /= (float)sum;
            }
            return (start, count, share);
        }
    }

    /// <summary>Kopierer et stykke skærm igen og igen til den samme hukommelse. En hver til de tråde, der læser hele tiden.</summary>
    public sealed class Grabber : IDisposable
    {
        private IntPtr _dc, _bitmap, _old, _bits;
        private int _w, _h;
        private int[] _px = [];

        /// <summary>Det samme stykke, men kun af Roblox-vinduet, uden det, der ligger oven på. null, når det ikke kan lade sig gøre lige nu.</summary>
        public PixelImage? FromWindow(D.Rectangle area)
        {
            var real = Real(area); if (real.Width != _w || real.Height != _h) Prepare(real.Width, real.Height);
            return Alone.Copy(real, _px) ? Fit(area) : null;
        }

        /// <summary>Billedet gælder kun, til der tages et nyt. Skal det gemmes, skal det kopieres.</summary>
        public unsafe PixelImage Take(D.Rectangle area)
        {
            var wanted = area; area = Real(area); if (area.Width != _w || area.Height != _h) Prepare(area.Width, area.Height);
            IntPtr screen = GetDC(IntPtr.Zero);
            if (screen == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            try { if (!BitBlt(_dc, 0, 0, _w, _h, screen, area.X, area.Y, 0x00CC0020)) throw new System.ComponentModel.Win32Exception(); }
            finally { ReleaseDC(IntPtr.Zero, screen); }
            GdiFlush();
            var from = new ReadOnlySpan<int>((void*)_bits, _px.Length); int i = 0, n = System.Numerics.Vector<int>.Count; var solid = new System.Numerics.Vector<int>(255 << 24);
            for (; i <= _px.Length - n; i += n) (new System.Numerics.Vector<int>(from[i..]) | solid).CopyTo(_px, i);
            for (; i < _px.Length; i++) _px[i] = from[i] | 255 << 24;
            if (Playback?.Invoke(area) is { } played) played.CopyTo(_px, 0);
            return Fit(wanted);
        }

        private int[] _small = []; private int _fitW, _fitH;
        /// <summary>Et stykke af det sidste billede med alle skærmens egne pixels. null, når spillet er tegnet ved omkring 100 %, for så er der ikke flere.</summary>
        internal ZoomPicture? Full(D.Rectangle part, double time)
        {
            if (_fitW <= 0 || _fitH <= 0 || _w < _fitW * 1.2) return null;
            double kx = _w / (double)_fitW, ky = _h / (double)_fitH; int x = (int)Math.Round(part.X * kx), y = (int)Math.Round(part.Y * ky), w = Math.Min(_w - x, (int)Math.Round(part.Width * kx)), h = Math.Min(_h - y, (int)Math.Round(part.Height * ky));
            if (x < 0 || y < 0 || w < 1 || h < 1) return null;
            var px = new int[w * h]; for (int i = 0; i < h; i++) Array.Copy(_px, (y + i) * _w + x, px, i * w, w);
            return new ZoomPicture(w, h, px, time) { Full = true };
        }
        /// <summary>Gør billedet lige så stort som ved 100 %. Hver ny pixel er gennemsnittet af det, den dækker.</summary>
        private PixelImage Fit(D.Rectangle wanted)
        {
            (_fitW, _fitH) = (wanted.Width, wanted.Height); if (_w == wanted.Width && _h == wanted.Height) return PixelImage.Of(_w, _h, _px);
            if (_small.Length != wanted.Width * wanted.Height) _small = new int[wanted.Width * wanted.Height];
            Shrink(_px, _w, _h, _small, wanted.Width, wanted.Height); return PixelImage.Of(wanted.Width, wanted.Height, _small);
        }

        private void Prepare(int w, int h)
        {
            Free();
            _dc = CreateCompatibleDC(IntPtr.Zero);
            var info = new BITMAPINFO { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
            _bitmap = CreateDIBSection(_dc, ref info, 0, out _bits, IntPtr.Zero, 0);
            if (_bitmap == IntPtr.Zero) { Free(); throw new System.ComponentModel.Win32Exception(); }
            _old = SelectObject(_dc, _bitmap); (_w, _h) = (w, h); _px = new int[w * h];
        }

        private void Free()
        {
            if (_old != IntPtr.Zero) SelectObject(_dc, _old);
            if (_bitmap != IntPtr.Zero) DeleteObject(_bitmap);
            if (_dc != IntPtr.Zero) DeleteDC(_dc);
            _dc = _bitmap = _old = _bits = IntPtr.Zero; _w = _h = 0;
        }

        public void Dispose() => Free();
    }

    [StructLayout(LayoutKind.Sequential)] private struct BITMAPINFO { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, XPels, YPels, Used, Important, Color; }
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("gdi32.dll", SetLastError = true)] private static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, uint how);

    private delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int what);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int what, out int value, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr h, ref POINT p);
}
