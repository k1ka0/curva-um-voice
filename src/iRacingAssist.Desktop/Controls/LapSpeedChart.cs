using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace iRacingAssist.Desktop.Controls;

/// <summary>
/// Gráfico de velocidade por distância da volta (0..100% do traçado), duas séries:
/// melhor volta (cinza) e última volta (vermelho). Desenhado direto no DrawingContext.
/// </summary>
public sealed class LapSpeedChart : FrameworkElement
{
    private static readonly Brush Background = Freeze(new SolidColorBrush(Color.FromRgb(15, 19, 26)));
    private static readonly Pen GridPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(31, 41, 55)), 1));
    private static readonly Pen BestPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(148, 163, 184)), 1.6) { LineJoin = PenLineJoin.Round });
    private static readonly Pen LastPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(225, 6, 0)), 1.8) { LineJoin = PenLineJoin.Round });
    private static readonly Brush LabelBrush = Freeze(new SolidColorBrush(Color.FromRgb(107, 114, 128)));

    public static readonly DependencyProperty BestSeriesProperty = DependencyProperty.Register(
        nameof(BestSeries), typeof(double[]), typeof(LapSpeedChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LastSeriesProperty = DependencyProperty.Register(
        nameof(LastSeries), typeof(double[]), typeof(LapSpeedChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public double[]? BestSeries
    {
        get => (double[]?)GetValue(BestSeriesProperty);
        set => SetValue(BestSeriesProperty, value);
    }

    public double[]? LastSeries
    {
        get => (double[]?)GetValue(LastSeriesProperty);
        set => SetValue(LastSeriesProperty, value);
    }

    private static T Freeze<T>(T value) where T : Freezable
    {
        value.Freeze();
        return value;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 60 || height < 40) return;

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        dc.DrawRoundedRectangle(Background, GridPen, new Rect(0, 0, width, height), 8, 8);

        var plot = new Rect(38, 8, width - 46, height - 26);

        var best = BestSeries;
        var last = LastSeries;
        var all = new List<double>();
        if (best is not null) all.AddRange(best);
        if (last is not null) all.AddRange(last);
        if (all.Count == 0)
        {
            var empty = new FormattedText("Sem voltas gravadas ainda — o gráfico aparece depois da primeira volta completa.",
                CultureInfo.GetCultureInfo("pt-BR"), FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, LabelBrush, dpi);
            dc.DrawText(empty, new Point((width - empty.Width) / 2, (height - empty.Height) / 2));
            return;
        }

        var min = Math.Max(0, Math.Floor((all.Min() - 5) / 20) * 20);
        var max = Math.Ceiling((all.Max() + 5) / 20) * 20;
        if (max - min < 20) max = min + 20;

        // linhas de grade + rotulos de velocidade (km/h)
        for (var i = 0; i <= 4; i++)
        {
            var y = plot.Top + plot.Height * i / 4;
            dc.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            var speed = max - (max - min) * i / 4;
            var label = Format(speed.ToString("0", CultureInfo.InvariantCulture), dpi);
            dc.DrawText(label, new Point(4, y - label.Height / 2));
        }

        // marcas de 25%, 50%, 75%
        for (var i = 1; i <= 3; i++)
        {
            var x = plot.Left + plot.Width * i / 4;
            dc.DrawLine(GridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
        }

        DrawSeries(dc, best, BestPen, plot, min, max);
        DrawSeries(dc, last, LastPen, plot, min, max);

        var start = Format("volta", dpi);
        dc.DrawText(start, new Point(plot.Left, plot.Bottom + 4));
    }

    private static void DrawSeries(DrawingContext dc, double[]? values, Pen pen, Rect plot, double min, double max)
    {
        if (values is not { Length: > 1 }) return;
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            for (var i = 0; i < values.Length; i++)
            {
                var x = plot.Left + plot.Width * i / (values.Length - 1);
                var y = plot.Bottom - plot.Height * (values[i] - min) / (max - min);
                if (i == 0) context.BeginFigure(new Point(x, y), false, false);
                else context.LineTo(new Point(x, y), true, true);
            }
        }

        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    private static FormattedText Format(string text, double dpi) =>
        new(text, CultureInfo.GetCultureInfo("pt-BR"), FlowDirection.LeftToRight, new Typeface("Segoe UI"), 10.5, LabelBrush, dpi);
}
