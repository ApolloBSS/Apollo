using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BssOverlay;

/// <summary>
/// Fliserne i rækker. Er de alle lige store, står de som i et almindeligt gitter. Er en af dem gjort større,
/// fylder den mere, og de andre lægger sig ved siden af den, så der ikke bliver huller.
/// </summary>
public sealed class TileGrid : Panel
{
    /// <summary>Hvor stor én flise kan være i procent. Man skifter mellem dem ved at højreklikke.</summary>
    public static readonly int[] Sizes = [100, 125, 150, 200];
    private const int Step = 25, Whole = 100 / Step;

    public static int Next(int size) => Sizes[(Array.IndexOf(Sizes, size) + 1) % Sizes.Length];
    public static Transform Scale(int size) { if (size == 100) return Transform.Identity; var s = new ScaleTransform(size / 100.0, size / 100.0); s.Freeze(); return s; }

    public int Columns { get; set; } = 1;

    /// <summary>Hvor hver flise skal stå, målt i almindelige fliser. Hver får den øverste plads, den kan være på, og så længst til venstre.</summary>
    public static (List<Point> Places, double Rows) Pack(IReadOnlyList<int> sizes, int columns)
    {
        var top = new int[Math.Max(columns * Whole, sizes.Count == 0 ? Whole : (sizes.Max() + Step - 1) / Step)]; var places = new List<Point>(sizes.Count);
        foreach (int size in sizes)
        {
            int wide = size / Step, best = 0, least = int.MaxValue;
            for (int x = 0; x + wide <= top.Length; x++) { int y = top.AsSpan(x, wide).ToArray().Max(); if (y < least) (best, least) = (x, y); }
            top.AsSpan(best, wide).Fill(least + wide); places.Add(new Point((double)best / Whole, (double)least / Whole));
        }
        return (places, (double)top.Max() / Whole);
    }

    /// <summary>Så mange kolonner, man har valgt, og flere, hvis de ellers ikke kan være på skærmen.</summary>
    public static int Fit(IReadOnlyList<int> sizes, int wanted, int maxRows)
    {
        if (sizes.Count == 0) return 1;
        int most = (sizes.Sum() + 99) / 100, columns = Math.Max(Math.Clamp(wanted, 1, most), (sizes.Max() + 99) / 100);
        while (columns < most && Pack(sizes, columns).Rows > maxRows) columns++;
        return columns;
    }

    private static int SizeOf(UIElement e) => e is FrameworkElement { LayoutTransform: ScaleTransform s } ? (int)Math.Round(s.ScaleX * 100) : 100;

    private Size _cell;

    protected override Size MeasureOverride(Size room)
    {
        double w = 0, h = 0; var all = InternalChildren.Cast<UIElement>().ToList();
        foreach (var e in all) { e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); double k = SizeOf(e) / 100.0; w = Math.Max(w, e.DesiredSize.Width / k); h = Math.Max(h, e.DesiredSize.Height / k); }
        _cell = new Size(w, h); return new Size(Columns * w, all.Count == 0 ? 0 : Pack(all.Select(SizeOf).ToList(), Columns).Rows * h);
    }

    protected override Size ArrangeOverride(Size room)
    {
        var all = InternalChildren.Cast<UIElement>().ToList(); var places = Pack(all.Select(SizeOf).ToList(), Columns).Places;
        for (int i = 0; i < all.Count; i++) { double k = SizeOf(all[i]) / 100.0; all[i].Arrange(new Rect(places[i].X * _cell.Width, places[i].Y * _cell.Height, k * _cell.Width, k * _cell.Height)); }
        return room;
    }
}
