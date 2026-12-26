using System.Globalization;
using System.Windows;
using System.Windows.Media;
using iRacingAssist.Core.Analysis;

namespace iRacingAssist.Desktop.Controls;

/// <summary>
/// Delta acumulado da volta comparada em relação à base ao longo da distância (segundos).
/// Acima de zero = perdendo tempo (vermelho); abaixo = ganhando (verde). Mostra o total e o pior trecho.
/// </summary>
public sealed class TraceDeltaChart : FrameworkElement
{
    public static readonly DependencyProperty ComparisonProperty = DependencyProperty.Register(
        nameof(Comparison), typeof(TraceComparison), typeof(TraceDeltaChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public TraceComparison? Comparison
    {
        get => (TraceComparison?)GetValue(ComparisonProperty);
        set => SetValue(ComparisonProperty, value);
    }

    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
    private static readonly Brush Grid = new SolidColorBrush(Color.FromArgb(0x40, 0x94, 0xA3, 0xB8));
    private static readonly Brush Zero = new SolidColorBrush(Color.FromArgb(0x90, 0x94, 0xA3, 0xB8));
    private static readonly Brush Losing = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
    private static readonly Brush Gaining = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 40 || height < 40) return;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var culture = CultureInfo.GetCultureInfo("pt-BR");

        var comparison = Comparison;
        if (comparison is not { Available: true, Buckets.Count: >= 2 })
        {
            var empty = new FormattedText("Escolha uma volta diferente da base em \"Comparar com\" para ver o delta acumulado",
                culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Muted, dpi);
            dc.DrawText(empty, new Point((width - empty.Width) / 2, (height - empty.Height) / 2));
            return;
        }

        const double left = 42, right = 10, top = 8, bottom = 18;
        var plotW = Math.Max(10, width - left - right);
        var plotH = Math.Max(10, height - top - bottom);
        var center = top + plotH / 2;

        var maxAbs = comparison.Buckets.Max(b => Math.Abs(b.DeltaSec));
        maxAbs = Math.Max(0.05, Math.Ceiling(maxAbs / 0.05) * 0.05);

        // grade: zero + metades
        var gridPen = new Pen(Grid, 1);
        var zeroPen = new Pen(Zero, 1.2);
        for (var i = -2; i <= 2; i++)
        {
            var y = center - i / 2.0 * (plotH / 2 - 2);
            dc.DrawLine(i == 0 ? zeroPen : gridPen, new Point(left, y), new Point(left + plotW, y));
            var value = maxAbs * i / 2.0;
            var label = new FormattedText($"{(value > 0 ? "+" : value < 0 ? "−" : "")}{Math.Abs(value).ToString("0.00", culture)} s",
                culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 9.5, Muted, dpi);
            dc.DrawText(label, new Point(left - label.Width - 4, y - label.Height / 2));
        }

        // linhas de distância a cada 25%
        for (var i = 0; i <= 4; i++)
        {
            var x = left + plotW * i / 4.0;
            dc.DrawLine(gridPen, new Point(x, top), new Point(x, top + plotH));
            var label = new FormattedText($"{i * 25}%", culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 9.5, Muted, dpi);
            dc.DrawText(label, new Point(x - label.Width / 2, top + plotH + 2));
        }

        var buckets = comparison.Buckets;
        double X(TraceBucket b) => left + plotW * b.Pct;
        double Y(TraceBucket b) => center - Math.Clamp(b.DeltaSec / maxAbs, -1, 1) * (plotH / 2 - 2);

        var penLosing = new Pen(Losing, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var penGaining = new Pen(Gaining, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        for (var i = 1; i < buckets.Count; i++)
        {
            var a = buckets[i - 1];
            var b = buckets[i];
            Pen pen;
            if (b.DeltaSec > a.DeltaSec + 1e-9) pen = penLosing;
            else if (b.DeltaSec < a.DeltaSec - 1e-9) pen = penGaining;
            else pen = b.DeltaSec > 0.0005 ? penLosing : penGaining;
            dc.DrawLine(pen, new Point(X(a), Y(a)), new Point(X(b), Y(b)));
        }

        // marcador do pior trecho
        if (comparison.WorstDeltaSec > 0.005)
        {
            var wpct = comparison.WorstDeltaPct;
            var bx = left + plotW * Math.Clamp(wpct, 0, 1);
            var wpen = new Pen(Losing, 1.2) { DashStyle = DashStyles.Dot };
            dc.DrawLine(wpen, new Point(bx, top), new Point(bx, top + plotH));
        }

        // texto do total no canto
        var sign = comparison.TotalDeltaSec >= 0 ? "+" : "−";
        var summary = new FormattedText(
            $"Total {sign}{Math.Abs(comparison.TotalDeltaSec).ToString("0.00", culture)} s · pior trecho +{comparison.WorstDeltaSec.ToString("0.00", culture)} s em {Math.Round(comparison.WorstDeltaPct * 100)}%",
            culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 10.5, comparison.TotalDeltaSec > 0.004 ? Losing : Muted, dpi);
        dc.DrawText(summary, new Point(left + 4, top - 2));
    }
}
