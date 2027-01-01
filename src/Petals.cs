using System;
using System.Collections.Generic;
using System.Linq;

namespace BssOverlay;

/// <summary>
/// Finder bladene fra blooms i buff-rækken. Alle blade har den samme form, og kun farven er forskellig, så der ledes efter formen, og farven giver navnet.
/// Formen og det blå, grønne, røde og cyan blad er målt på rigtige pixels fra spillet. De andre farver er sat efter billeder i guides.
/// Bunden bag bladet er en gennemsigtig tone af bladets farve, der tømmes oppefra og ned på 8 sekunder. Det er målt i tre hele forløb.
/// Det hvide og det sorte blad har deres egne ikoner i Buffs.cs, fordi en hvid eller sort flade ikke har nogen farve at gå efter.
/// </summary>
internal static class Petals
{
    private const int Size = BuffTemplate.Size, DigitTop = 21, DigitLeft = 8;
    private readonly record struct Spot(int X, int Y, double Shade);
    private static readonly Spot[] Leaf, Edge, Around, Probe;

    static Petals()
    {
        var shape = Catalog.IconPixels("petalshape"); List<Spot> leaf = [], edge = [], around = [];
        bool Is(int x, int y, bool wantLeaf) => x is >= 0 and < Size && y is >= 0 and < Size && (wantLeaf ? shape[x, y].G > 128 : shape[x, y].B > 128);
        for (int y = 1; y < Size - 1; y++)
            for (int x = 1; x < Size - 1; x++)
            {
                if (y >= DigitTop && x >= DigitLeft) continue; // her kan der stå et tal
                double shade = shape[x, y].R / 200.0;
                if (Is(x, y, true)) leaf.Add(new(x, y, shade));
                else if (Is(x, y, false)) edge.Add(new(x, y, shade));
                else if (y is > 5 and < DigitTop && Enumerable.Range(1, 5).Any(d => Is(x + d, y, true) || Is(x - d, y, true)) && !Enumerable.Range(-1, 3).Any(d => Is(x + d, y, true) || Is(x + d, y, false) || Is(x, y + d, true) || Is(x, y + d, false))) around.Add(new(x, y, 0));
            }
        Leaf = [.. leaf]; Edge = [.. edge]; Around = [.. around];
        var light = Leaf.Where(p => p.Shade > 0.92).ToArray(); Probe = [.. Enumerable.Range(0, 6).Select(i => light[(int)((i + 0.5) * light.Length / 6)])];
    }

    /// <summary>Bladets navn ud fra farven. Null, hvis det er hvidt, sort eller slet ingen bladfarve.</summary>
    internal static string? Name((double R, double G, double B) c)
    {
        double max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B)), span = max - min;
        if (max < 90) return null;
        double strength = span / max;
        if (strength < 0.10) return max < 165 ? "greypetal" : null;
        if (strength < 0.34 || max < 130) return null; // ingen af bladene er så blege eller så mørke
        double hue = 60 * (max == c.R ? (c.G - c.B) / span : max == c.G ? 2 + (c.B - c.R) / span : 4 + (c.R - c.G) / span); if (hue < 0) hue += 360;
        return hue switch
        {
            < 13 or >= 338 => "redpetal", < 32 => "scarletpetal", < 50 => "merigoldpetal", < 76 => "yellowpetal", < 150 => "greenpetal", < 205 => "cyanpetal", < 244 => "bluepetal",
            < 292 => strength > 0.64 ? "violetpetal" : "periwinklepetal", _ => "pinkpetal"
        };
    }

    /// <summary>Alle blade i rækken. Er der to af samme slags, gælder det, der ligner mest.</summary>
    /// <param name="near">Hvor bladene lige var, som midtpunkter. Dér er kravet lavere.</param>
    public static void Find(PixelImage img, int row, int maxX, int size, IReadOnlyCollection<int> near, Dictionary<string, BuffReading> found)
    {
        int y = row + (Size - size) / 2; if (y < 2 || y + size + 1 >= img.Height) return;
        Span<int> map = stackalloc int[Size]; for (int i = 0; i < Size; i++) map[i] = (int)((i + 0.5) * size / Size);
        maxX = Math.Min(maxX, img.Width - size); var data = img.Data; int width = img.Width; Span<int> probe = stackalloc int[Probe.Length];
        for (int i = 0; i < Probe.Length; i++) probe[i] = (y + map[Probe[i].Y]) * width + map[Probe[i].X];
        var dark = Edge[Edge.Length / 3]; int darkAt = (y + map[dark.Y]) * width + map[dark.X];
        for (int x = 0; x <= maxX; x++)
        {
            // Hurtig sortering: de lyse punkter i bladet er ens, og kanten er mørkere.
            int first = data[probe[0] + x], r = (first >> 16) & 255, g = (first >> 8) & 255, b = first & 255, top = Math.Max(r, Math.Max(g, b));
            if (top < 80 || Far(data[darkAt + x], r, g, b) < top / 7) continue;
            int misses = 0; for (int i = 1; i < probe.Length; i++) if (Far(data[probe[i] + x], r, g, b) > 34) misses++;
            if (misses > 1) continue;
            bool known = false; foreach (int c in near) known |= Math.Abs(x + size / 2 - c) <= 40;
            if (Match(img, x, y, size, map, known ? 0.78 : 0.88) is not { } hit) continue;
            if (!found.TryGetValue(hit.Id, out var old) || old.Score < hit.Reading.Score) found[hit.Id] = hit.Reading;
        }
    }

    private static int Far(int p, int r, int g, int b) => Math.Max(Math.Abs(((p >> 16) & 255) - r), Math.Max(Math.Abs(((p >> 8) & 255) - g), Math.Abs((p & 255) - b)));

    private static (string Id, BuffReading Reading)? Match(PixelImage img, int x, int y, int size, Span<int> map, double least)
    {
        // Bladets farve er gennemsnittet af de lyse punkter, når hvert punkts egen skygge er regnet fra.
        double sr = 0, sg = 0, sb = 0, sum = 0;
        foreach (var p in Leaf) { if (p.Shade < 0.85) continue; var q = img[x + map[p.X], y + map[p.Y]]; sr += q.R; sg += q.G; sb += q.B; sum += p.Shade; }
        double r = sr / sum, g = sg / sum, b = sb / sum;
        if (Name((r, g, b)) is not { } id) return null;
        bool grey = id == "greypetal"; int ok = 0, allowed = (int)(Leaf.Length * (1 - least)), miss = 0; double room = grey ? 16 : 30;
        foreach (var p in Leaf)
        {
            var q = img[x + map[p.X], y + map[p.Y]];
            if (Math.Abs(q.R - r * p.Shade) <= room && Math.Abs(q.G - g * p.Shade) <= room && Math.Abs(q.B - b * p.Shade) <= room) ok++; else if (++miss > allowed) return null;
        }
        // Kanten er mørk hele vejen rundt.
        double top = Math.Max(r, Math.Max(g, b)); int dark = 0;
        foreach (var p in Edge) if (Colors.Max(img[x + map[p.X], y + map[p.Y]]) < top * 0.74) dark++;
        double rim = dark / (double)Edge.Length; if (rim < least - 0.12) return null;
        // Uden om bladet er der noget andet end bladets egen farve. Ellers er det bare en farvet flade med streger.
        int same = 0; double close = grey ? 7 : 40;
        foreach (var p in Around) { var q = img[x + map[p.X], y + map[p.Y]]; if (Math.Abs(q.R - r) < close && Math.Abs(q.G - g) < close && Math.Abs(q.B - b) < close) same++; }
        if (same > Around.Length * 0.3) return null;
        var (low, high) = Left(img, x, y, size, map, (r, g, b), grey);
        return (id, new BuffReading(x, y, low, high, null, ok / (double)Leaf.Length * 0.7 + rim * 0.3, size));
    }

    /// <summary>
    /// Hvor meget tid der er tilbage, set på bunden til venstre for bladet, hvor der aldrig står et tal. Rækkerne under kanten har bladets tone, og rækkerne over har ikke.
    /// Kan kanten ikke ses, er svaret "et sted mellem 0 og 1", og så går uret videre af sig selv.
    /// </summary>
    private static (double Low, double High) Left(PixelImage img, int x, int y, int size, Span<int> map, (double R, double G, double B) c, bool grey)
    {
        Span<double> tone = stackalloc double[Size]; Span<double> four = stackalloc double[4];
        // Tonen er den del af farven, der ikke er lys og mørke, så skygger og sol i spillet ikke tæller med. Den grå har kun lyset at gå efter.
        double mean = (c.R + c.G + c.B) / 3, ur = c.R - mean, ug = c.G - mean, ub = c.B - mean, length = Math.Sqrt(ur * ur + ug * ug + ub * ub);
        for (int r = 0; r < Size; r++)
        {
            for (int i = 0; i < 4; i++) { var q = img[x + map[1 + i], y + map[r]]; four[i] = grey ? (q.R + q.G + q.B) / 3.0 : (q.R * ur + q.G * ug + q.B * ub) / length; }
            four.Sort(); tone[r] = (four[1] + four[2]) / 2;
        }
        double need = grey ? 16 : Math.Max(12, length * 0.09), best = 0; int at = -1;
        // Kanten kan være udvisket over nogle rækker, så der sammenlignes med lidt afstand. Den er dér, hvor tonen er halvvejs.
        for (int k = 1; k <= Size - 2; k++)
        {
            double under = Math.Min(tone[Math.Min(k + 2, Size - 1)], tone[Math.Min(k + 3, Size - 1)]), over = Math.Max(tone[Math.Max(0, k - 3)], tone[Math.Max(0, k - 4)]);
            if (under - over > best) { best = under - over; double half = (under + over) / 2; at = Math.Max(1, k - 3); while (at < Math.Min(k + 3, Size - 1) && tone[at] < half) at++; }
        }
        if (best >= need)
        {
            // Kanten er skarp, og resten er jævnt. Er der lige så store hop andre steder, er det spillet bagved.
            double above = 0, below = 0; for (int r = 0; r < Size; r++) if (r < at) above += tone[r]; else below += tone[r];
            above /= at; below /= Size - at;
            if (below - above > best * 0.55)
            {
                double edge = (Size - at + 0.5) / Size; // hoppet deles tit over to rækker
                return (Math.Max(0, edge - 1.0 / Size), Math.Min(1, edge + 1.0 / Size));
            }
            return (0, 1);
        }
        if (grey) return (0, 1);
        double all = 0, first = 0, last = 0; for (int r = 1; r < Size - 1; r++) { all += tone[r]; if (r < 8) first += tone[r]; if (r >= Size - 8) last += tone[r]; } all /= Size - 2;
        if (Math.Abs(first - last) > 7 * need * 0.6) return (0, 1); // ujævn, men uden en tydelig kant
        // Ingen kant: enten er den helt fuld, eller også er den lige ved at være tom.
        if (all > length * 0.27) return (1 - 3.0 / Size, 1);
        return all < length * 0.10 ? (0, 3.0 / Size) : (0, 1);
    }
}
