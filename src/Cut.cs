using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BssOverlay;

public enum CutShape { /// <summary>Hjørnet øverst til venstre og nederst til højre er skåret af.</summary>
    Corners, /// <summary>En aflang celle med spidse ender.</summary>
    Ends, /// <summary>En celle fra en bikage med spidsen opad.</summary>
    Cell, /// <summary>En almindelig fane med runde hjørner.</summary>
    Round }

/// <summary>En ramme, der er skåret som en celle i en bikage. Alt i menuen, der før havde runde hjørner, bruger den.</summary>
public class Cut : Border
{
    public static readonly DependencyProperty ShapeProperty = DependencyProperty.Register(nameof(Shape), typeof(CutShape), typeof(Cut), new FrameworkPropertyMetadata(CutShape.Corners, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty DepthProperty = DependencyProperty.Register(nameof(Depth), typeof(double), typeof(Cut), new FrameworkPropertyMetadata(9.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public CutShape Shape { get => (CutShape)GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }
    /// <summary>Hvor meget der skæres af.</summary>
    public double Depth { get => (double)GetValue(DepthProperty); set => SetValue(DepthProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double edge = BorderBrush is null ? 0 : BorderThickness.Left, o = edge / 2, w = ActualWidth - o, h = ActualHeight - o; if (w <= o || h <= o) return;
        if (Shape == CutShape.Round) { dc.DrawRoundedRectangle(Background, edge > 0 ? new Pen(BorderBrush, edge) : null, new Rect(o, o, w - o, h - o), Depth, Depth); return; }
        double d = Math.Min(Depth, Math.Min(ActualWidth, ActualHeight) / 2), mid = ActualHeight / 2;
        Point[] at = Shape switch
        {
            CutShape.Ends => [new(o + d, o), new(w - d, o), new(w, mid), new(w - d, h), new(o + d, h), new(o, mid)],
            CutShape.Cell => [new(ActualWidth / 2, o), new(w, ActualHeight * 0.25), new(w, ActualHeight * 0.75), new(ActualWidth / 2, h), new(o, ActualHeight * 0.75), new(o, ActualHeight * 0.25)],
            _ => [new(o + d, o), new(w, o), new(w, h - d), new(w - d, h), new(o, h), new(o, o + d)]
        };
        var shape = new StreamGeometry(); using (var to = shape.Open()) { to.BeginFigure(at[0], true, true); to.PolyLineTo(at[1..], true, true); } shape.Freeze();
        dc.DrawGeometry(Background, edge > 0 ? new Pen(BorderBrush, edge) { LineJoin = PenLineJoin.Round } : null, shape);
    }
}
