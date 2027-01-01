using System;
using System.Collections.Generic;
using System.Linq;

namespace BssOverlay;

/// <summary>Læser spillets hvide tal med sort kant, fx "x10" på en buff eller "22" på en tæller.</summary>
public static class DigitReader
{
    private const int Threshold = 150, GridW = 5, GridH = 7;

    public sealed record Glyph(int Left, int Top, int[,] Pixels)
    {
        public int Width => Pixels.GetLength(0);
        public int Height => Pixels.GetLength(1);
    }

    /// <param name="count">Kræv præcis så mange cifre. 0 = ét eller to.</param>
    /// <summary>Tallet i området. Found er false, når der slet ikke står noget; Value er null, når det ikke kan læses sikkert.</summary>
    public static (bool Found, int? Value) Read(PixelImage img, int x0, int y0, int w, int h, double scale = 1, int count = 0, int light = Threshold, bool inside = false, bool white = false, bool small = false)
    {
        var first = Once(img, x0, y0, w, h, scale, count, light, inside, white, small: small);
        if (first.Value is not null) return first;
        // På et hvidt ikon (Haste) er kanten om tallet så lys, at tallet kan hænge sammen med ikonet, især når skærmen er skaleret. Så gøres billedet skarpere, og kun det helt hvide tæller.
        // Der skal stå et x foran, for ellers kan selve tegningen (benene på Haste) ligne et tal.
        if (inside) return first;
        foreach (var (more, sharp) in Again) if (Once(img, x0, y0, w, h, scale, count, Math.Max(light, more), inside, white, true, sharp, small) is { Value: > 1 } hit) return hit; // spillet skriver aldrig x1
        return first;
    }

    private static readonly (int Light, double Sharp)[] Again = [(180, 0), (205, 0), (225, 0), (150, 0.8), (190, 0.8), (225, 0.8), (190, 1.6)];

    private static (bool Found, int? Value) Once(PixelImage img, int x0, int y0, int w, int h, double scale, int count, int light, bool inside, bool white, bool cross = false, double sharp = 0, bool small = false)
    {
        // Spillets tal har altid en tyk sort (eller meget mørk) kant. Uden sort er det bare lyse dele af ikonet.
        // Er skærmen skaleret, er billedet gjort mindre, og så er den tynde sorte kant blevet mørkegrå.
        int black = 0; var (darkest, enough) = cross || ScreenGrab.Zoom > 1.01 ? (230, 36) : (135, 20);
        for (int i = 0; i < w; i++)
            for (int j = 0; j < h; j++)
                if (img.Contains(x0 + i, y0 + j) && img[x0 + i, y0 + j] is var p && p.R + p.G + p.B < darkest) black++;
        if (black < enough) return (false, null);

        var glyphs = Glyphs(img, x0, y0, w, h, light, white, sharp);
        if (inside) glyphs.RemoveAll(g => g.Top == 0 || g.Left == 0 || g.Left + g.Width == w || g.Top + g.Height == h); // rører kanten: det er spillet bagved
        // Cifre er 11-13 pixels høje, "x" er kun ca. 9. Det skiller dem ad.
        var digits = glyphs.Where(g => g.Height >= 10.6 * scale && g.Height <= 14.4 * scale && g.Width >= 2 && g.Width <= 11.4 * scale).ToList();
        if (digits.Count == 0) return (glyphs.Any(g => g.Height >= 6.6 * scale && g.Height <= 10.4 * scale && g.Width >= 5.6 * scale && g.Width <= 10.4 * scale), null);
        if (cross && !glyphs.Any(g => g.Left < digits[0].Left && digits[0].Left - g.Left - g.Width <= 4 * scale && g.Height >= 6.6 * scale && g.Height <= 10.4 * scale && g.Width >= 5.6 * scale && g.Width <= 10.4 * scale)) return (true, null);
        if (count > 0 ? digits.Count != count : digits.Count > 2) return (true, null);
        if ( digits.Max(g => g.Top) - digits.Min(g => g.Top) > 2) return (true, null);
        int value = 0;
        foreach (var g in digits)
        {
            if (Classify(g, small) is not { } d) return (true, null);
            value = value * 10 + d;
        }
        return (true, value);
    }

    private static int? Classify(Glyph g, bool small)
    {
        string n = Normalize(g.Pixels);
        var ranked = (small ? DigitTemplates.Small : DigitTemplates.All)
            .GroupBy(t => t.Digit)
            .Select(group => (Digit: group.Key, Dist: group.Min(t => Distance(t.Grid, n))))
            .OrderBy(t => t.Dist).Take(2).ToArray();
        // Skal både ligne godt og være tydeligt bedre end nummer to.
        return ranked[0].Dist < 1.5 && ranked[1].Dist - ranked[0].Dist > 0.3 ? ranked[0].Digit : null;
    }

    private static double Distance(string a, string b)
    {
        int sum = 0;
        for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
        return sum / (double)a.Length;
    }

    /// <summary>Sammenhængende hvide figurer fra venstre mod højre.</summary>
    /// <param name="white">Ikonet er selv lyst (Pop Star). Så tæller farvede punkter mindre, og kun det helt hvide er tal.</param>
    public static List<Glyph> Glyphs(PixelImage img, int x0, int y0, int w, int h, int light = Threshold, bool white = false, double sharp = 0)
    {
        var lum = new int[w, h];
        for (int i = 0; i < w; i++)
            for (int j = 0; j < h; j++)
                if (img.Contains(x0 + i, y0 + j))
                {
                    var p = img[x0 + i, y0 + j];
                    lum[i, j] = Math.Min(p.R, Math.Min(p.G, p.B));
                    if (white) lum[i, j] = Math.Max(0, 2 * lum[i, j] - Math.Max(p.R, Math.Max(p.G, p.B)));
                }

        if (sharp > 0)
        {
            var soft = lum; lum = new int[w, h];
            for (int i = 0; i < w; i++)
                for (int j = 0; j < h; j++)
                {
                    int near = soft[Math.Max(0, i - 1), j] + soft[Math.Min(w - 1, i + 1), j] + soft[i, Math.Max(0, j - 1)] + soft[i, Math.Min(h - 1, j + 1)];
                    lum[i, j] = Math.Clamp((int)(soft[i, j] + sharp * (soft[i, j] - near / 4.0)), 0, 255);
                }
        }
        var seen = new bool[w, h];
        var found = new List<Glyph>();
        var todo = new Stack<(int X, int Y)>();
        for (int i = 0; i < w; i++)
            for (int j = 0; j < h; j++)
            {
                if (seen[i, j] || lum[i, j] < light) continue;
                var part = new List<(int X, int Y)>();
                todo.Push((i, j)); seen[i, j] = true;
                while (todo.Count > 0)
                {
                    var (a, b) = todo.Pop();
                    part.Add((a, b));
                    for (int n = Math.Max(0, a - 1); n <= Math.Min(w - 1, a + 1); n++)
                        for (int m = Math.Max(0, b - 1); m <= Math.Min(h - 1, b + 1); m++)
                            if (!seen[n, m] && lum[n, m] >= light) { seen[n, m] = true; todo.Push((n, m)); }
                }
                int l = part.Min(q => q.X), r = part.Max(q => q.X), t = part.Min(q => q.Y), d = part.Max(q => q.Y);
                if (part.Count < 8 || d - t < 5) continue; // støv
                var g = new int[r - l + 1, d - t + 1];
                foreach (var (a, b) in part) g[a - l, b - t] = lum[a, b];
                found.Add(new Glyph(l, t, g));
            }
        return found.OrderBy(f => f.Left).ToList();
    }

    /// <summary>Skalerer et tegn til 5×7 felter med værdier 0-9, så det kan sammenlignes med skabelonerne.</summary>
    public static string Normalize(int[,] g)
    {
        int w = g.GetLength(0), h = g.GetLength(1);
        const int sub = 6;
        var s = new char[GridW * GridH];
        for (int j = 0; j < GridH; j++)
            for (int i = 0; i < GridW; i++)
            {
                double sum = 0;
                for (int a = 0; a < sub; a++)
                    for (int b = 0; b < sub; b++)
                        sum += g[(int)((i + (a + 0.5) / sub) * w / GridW), (int)((j + (b + 0.5) / sub) * h / GridH)];
                s[j * GridW + i] = (char)('0' + (int)Math.Round(sum / (sub * sub) / 255 * 9));
            }
        return new string(s);
    }
}
