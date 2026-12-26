using System.Globalization;
using System.Windows;
using System.Windows.Media;
using iRacingAssist.Core.Analysis;

namespace iRacingAssist.Desktop.Controls;

/// <summary>
/// Traçado da pista com DUAS voltas sobrepostas: a base em cinza (fina) e a comparada colorida
/// pelo estado do pedal — verde acelera, vermelho freia, âmbar parcial/sem pedal. Números de curva
/// e bolinha de largada (da base).
/// </summary>
public sealed class TraceLinesView : FrameworkElement
{
    public static readonly DependencyProperty BaseTraceProperty = DependencyProperty.Register(
        nameof(BaseTrace), typeof(TraceSample[]), typeof(TraceLinesView),
        new FrameworkPropertyMetadata(Array.Empty<TraceSample>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CompareTraceProperty = DependencyProperty.Register(
        nameof(CompareTrace), typeof(TraceSample[]), typeof(TraceLinesView),
        new FrameworkPropertyMetadata(Array.Empty<TraceSample>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CornersProperty = DependencyProperty.Register(
        nameof(Corners), typeof(CornerStat[]), typeof(TraceLinesView),
        new FrameworkPropertyMetadata(Array.Empty<CornerStat>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public TraceSample[] BaseTrace
    {
        get => (TraceSample[])GetValue(BaseTraceProperty);
        set => SetValue(BaseTraceProperty, value);
    }

    public TraceSample[] CompareTrace
    {
        get => (TraceSample[])GetValue(CompareTraceProperty);
        set => SetValue(CompareTraceProperty, value);
    }

    public CornerStat[] Corners
    {
        get => (CornerStat[])GetValue(CornersProperty);
        set => SetValue(CornersProperty, value);
    }

    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
    private static readonly Color BaseColor = Color.FromRgb(0x64, 0x74, 0x8B);
    private static readonly Color AccelColor = Color.FromRgb(0x22, 0xC5, 0x5E);
    private static readonly Color BrakeColor = Color.FromRgb(0xEF, 0x44, 0x44);
    private static readonly Color PartialColor = Color.FromRgb(0xF5, 0x9E, 0x0B);

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 20 || height < 20) return;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var culture = CultureInfo.GetCultureInfo("pt-BR");

        var baseTrace = (BaseTrace ?? Array.Empty<TraceSample>()).Where(s => s.LatDeg != 0 || s.LonDeg != 0).ToArray();
        var compareTrace = (CompareTrace ?? Array.Empty<TraceSample>()).Where(s => s.LatDeg != 0 || s.LonDeg != 0).ToArray();
        var all = baseTrace.Concat(compareTrace).ToArray();
        if (all.Length < 10)
        {
            var text = new FormattedText("Traçado não disponível (volta sem posição Lat/Lon)",
                culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Muted, dpi);
            dc.DrawText(text, new Point((width - text.Width) / 2, (height - text.Height) / 2));
            return;
        }

        var minLat = all.Min(p => p.LatDeg);
        var maxLat = all.Max(p => p.LatDeg);
        var minLon = all.Min(p => p.LonDeg);
        var maxLon = all.Max(p => p.LonDeg);
        var aspect = Math.Max(0.2, Math.Cos((minLat + maxLat) / 2 * Math.PI / 180.0));
        var spanX = (maxLon - minLon) * aspect;
        var spanY = maxLat - minLat;
        if (spanX <= 1e-9 || spanY <= 1e-9) return;

        const double pad = 20;
        var scale = Math.Min((width - 2 * pad) / spanX, (height - 2 * pad) / spanY);
        var offsetX = (width - spanX * scale) / 2;
        var offsetY = (height - spanY * scale) / 2;
        Point Map(TraceSample s) => new(
            offsetX + (s.LonDeg - minLon) * aspect * scale,
            offsetY + (maxLat - s.LatDeg) * scale);

        // volta base: linha fina cinza
        if (baseTrace.Length >= 2)
        {
            var pen = MakePen(BaseColor, 1.8);
            for (var i = 1; i < baseTrace.Length; i++)
            {
                var a = baseTrace[i - 1];
                var b = baseTrace[i];
                if (a.Pct > b.Pct + 0.5) continue;
                dc.DrawLine(pen, Map(a), Map(b));
            }
        }

        // volta comparada: colorida pelo estado do pedal
        if (compareTrace.Length >= 2)
        {
            var pens = new Dictionary<PedalState, Pen>
            {
                [PedalState.Accelerating] = MakePen(AccelColor, 3.2),
                [PedalState.Braking] = MakePen(BrakeColor, 3.2),
                [PedalState.Partial] = MakePen(PartialColor, 3.2),
                [PedalState.Coasting] = MakePen(PartialColor, 3.2),
            };
            for (var i = 1; i < compareTrace.Length; i++)
            {
                var a = compareTrace[i - 1];
                var b = compareTrace[i];
                if (a.Pct > b.Pct + 0.5) continue;
                var state = LapTraceComparer.Classify((a.Throttle + b.Throttle) / 2.0, (a.Brake + b.Brake) / 2.0);
                dc.DrawLine(pens[state], Map(a), Map(b));
            }
        }

        // números de curva (da base)
        var cornerBrush = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9));
        cornerBrush.Freeze();
        var outline = new SolidColorBrush(Color.FromRgb(0x0E, 0x11, 0x16));
        outline.Freeze();
        if (baseTrace.Length >= 5)
        {
            foreach (var corner in Corners ?? Array.Empty<CornerStat>())
            {
                var nearest = baseTrace.OrderBy(s => CornerAnalyzer.PctDistance(s.Pct, corner.ApexPct)).First();
                var p = Map(nearest);
                var label = new FormattedText(corner.Index.ToString(), culture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 11, cornerBrush, dpi);
                var box = new Rect(p.X - label.Width / 2 - 1, p.Y - label.Height / 2 - 1, label.Width + 2, label.Height + 2);
                dc.DrawRoundedRectangle(outline, null, box, 3, 3);
                dc.DrawText(label, new Point(p.X - label.Width / 2, p.Y - label.Height / 2));
            }

            var first = Map(baseTrace[0]);
            dc.DrawEllipse(Brushes.White, new Pen(outline, 1.5), first, 4, 4);
        }
    }

    private static Pen MakePen(Color color, double thickness)
    {
        var brush = new SolidColorBrush(color);
        if (color == BaseColor) brush.Opacity = 0.85;
        brush.Freeze();
        var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }
}
