using System.Globalization;
using System.Windows;
using System.Windows.Media;
using iRacingAssist.Core.Analysis;

namespace iRacingAssist.Desktop.Controls;

/// <summary>
/// Traçado da pista desenhado a partir da posição (Lat/Lon) da volta: linha colorida pela
/// velocidade, marca de largada e o número de cada curva detectada.
/// </summary>
public sealed class TrackMapView : FrameworkElement
{
    public static readonly DependencyProperty TraceProperty = DependencyProperty.Register(
        nameof(Trace), typeof(TraceSample[]), typeof(TrackMapView),
        new FrameworkPropertyMetadata(Array.Empty<TraceSample>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CornersProperty = DependencyProperty.Register(
        nameof(Corners), typeof(CornerStat[]), typeof(TrackMapView),
        new FrameworkPropertyMetadata(Array.Empty<CornerStat>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public TraceSample[] Trace
    {
        get => (TraceSample[])GetValue(TraceProperty);
        set => SetValue(TraceProperty, value);
    }

    public CornerStat[] Corners
    {
        get => (CornerStat[])GetValue(CornersProperty);
        set => SetValue(CornersProperty, value);
    }

    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 20 || height < 20) return;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        var trace = Trace ?? Array.Empty<TraceSample>();
        var pontos = trace.Where(s => s.LatDeg != 0 || s.LonDeg != 0).ToList();
        if (pontos.Count < 10)
        {
            var text = new FormattedText("Traçado não disponível (volta sem posição Lat/Lon)",
                CultureInfo.GetCultureInfo("pt-BR"), FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 12, Muted, dpi);
            dc.DrawText(text, new Point((width - text.Width) / 2, (height - text.Height) / 2));
            return;
        }

        var minLat = pontos.Min(p => p.LatDeg);
        var maxLat = pontos.Max(p => p.LatDeg);
        var minLon = pontos.Min(p => p.LonDeg);
        var maxLon = pontos.Max(p => p.LonDeg);
        // corrige o aspecto: 1 grau de longitude é menor que 1 de latitude
        var aspect = Math.Max(0.2, Math.Cos((minLat + maxLat) / 2 * Math.PI / 180.0));
        var spanX = (maxLon - minLon) * aspect;
        var spanY = maxLat - minLat;
        if (spanX <= 1e-9 || spanY <= 1e-9) return;

        const double pad = 22;
        var scale = Math.Min((width - 2 * pad) / spanX, (height - 2 * pad) / spanY);
        var offsetX = (width - spanX * scale) / 2;
        var offsetY = (height - spanY * scale) / 2;

        Point Map(TraceSample s) => new(
            offsetX + (s.LonDeg - minLon) * aspect * scale,
            offsetY + (maxLat - s.LatDeg) * scale);

        var speeds = trace.Select(s => s.SpeedKmh).ToList();
        var minSpeed = speeds.Min();
        var maxSpeed = Math.Max(minSpeed + 1, speeds.Max());

        var thickness = Math.Clamp(Math.Min(width, height) / 90.0, 2.2, 5.0);
        for (var i = 1; i < trace.Length; i++)
        {
            var a = trace[i - 1];
            var b = trace[i];
            if ((a.LatDeg == 0 && a.LonDeg == 0) || (b.LatDeg == 0 && b.LonDeg == 0)) continue;
            // quebra o traço quando a volta cruza a linha (pulo de 0,99 -> 0,00)
            if (a.Pct > b.Pct + 0.5) continue;
            var t = (Math.Clamp((a.SpeedKmh + b.SpeedKmh) / 2.0, minSpeed, maxSpeed) - minSpeed) / (maxSpeed - minSpeed);
            var colorBrush = new SolidColorBrush(SpeedColor(t));
            colorBrush.Freeze();
            var pen = new Pen(colorBrush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            dc.DrawLine(pen, Map(a), Map(b));
        }

        // número das curvas (no ponto mais próximo do ápice)
        var cornerBrush = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9));
        cornerBrush.Freeze();
        var outline = new SolidColorBrush(Color.FromRgb(0x0E, 0x11, 0x16));
        outline.Freeze();
        foreach (var corner in Corners ?? Array.Empty<CornerStat>())
        {
            var nearest = trace.OrderBy(s => CornerAnalyzer.PctDistance(s.Pct, corner.ApexPct)).First();
            var p = Map(nearest);
            var label = new FormattedText(corner.Index.ToString(), CultureInfo.GetCultureInfo("pt-BR"), FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 11, cornerBrush, dpi);
            var box = new Rect(p.X - label.Width / 2 - 1, p.Y - label.Height / 2 - 1, label.Width + 2, label.Height + 2);
            dc.DrawRoundedRectangle(outline, null, box, 3, 3);
            dc.DrawText(label, new Point(p.X - label.Width / 2, p.Y - label.Height / 2));
        }

        // largada/chegada: bolinha branca no primeiro ponto
        var first = Map(trace[0]);
        dc.DrawEllipse(Brushes.White, new Pen(outline, 1.5), first, 4, 4);
    }

    private static Color SpeedColor(double t)
    {
        // azul (lento) -> ciano -> verde -> amarelo -> vermelho (rápido)
        t = Math.Clamp(t, 0, 1);
        var stops = new (double At, Color Color)[]
        {
            (0.00, Color.FromRgb(0x38, 0x6B, 0xFF)),
            (0.35, Color.FromRgb(0x22, 0xC5, 0x5E)),
            (0.65, Color.FromRgb(0xF5, 0x9E, 0x0B)),
            (0.85, Color.FromRgb(0xEF, 0x44, 0x44)),
            (1.00, Color.FromRgb(0xE1, 0x06, 0x00)),
        };
        for (var i = 1; i < stops.Length; i++)
        {
            if (t > stops[i].At) continue;
            var a = stops[i - 1];
            var b = stops[i];
            var f = (t - a.At) / (b.At - a.At);
            return Color.FromRgb(
                (byte)(a.Color.R + (b.Color.R - a.Color.R) * f),
                (byte)(a.Color.G + (b.Color.G - a.Color.G) * f),
                (byte)(a.Color.B + (b.Color.B - a.Color.B) * f));
        }

        return stops[^1].Color;
    }
}
