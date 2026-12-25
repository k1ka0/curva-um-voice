using System.Globalization;
using System.Windows;
using System.Windows.Media;
using iRacingAssist.Core.Analysis;

namespace iRacingAssist.Desktop.Controls;

/// <summary>
/// Velocidade × distância da volta para duas voltas (base em cinza, comparação em vermelho),
/// com as barras de freio embaixo (base em cinza claro, comparação em vermelho).
/// </summary>
public sealed class LapCompareChart : FrameworkElement
{
    public static readonly DependencyProperty BaseTraceProperty = DependencyProperty.Register(
        nameof(BaseTrace), typeof(TraceSample[]), typeof(LapCompareChart),
        new FrameworkPropertyMetadata(Array.Empty<TraceSample>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CompareTraceProperty = DependencyProperty.Register(
        nameof(CompareTrace), typeof(TraceSample[]), typeof(LapCompareChart),
        new FrameworkPropertyMetadata(Array.Empty<TraceSample>(), FrameworkPropertyMetadataOptions.AffectsRender));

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

    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
    private static readonly Brush Grid = new SolidColorBrush(Color.FromArgb(0x40, 0x94, 0xA3, 0xB8));
    private static readonly Brush BaseSpeed = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
    private static readonly Brush CompareSpeed = new SolidColorBrush(Color.FromRgb(0xE1, 0x06, 0x00));
    private static readonly Brush BaseBrake = new SolidColorBrush(Color.FromArgb(0x90, 0x94, 0xA3, 0xB8));
    private static readonly Brush CompareBrake = new SolidColorBrush(Color.FromArgb(0xE0, 0xE1, 0x06, 0x00));

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 40 || height < 40) return;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var culture = CultureInfo.GetCultureInfo("pt-BR");

        var baseTrace = BaseTrace ?? Array.Empty<TraceSample>();
        var compareTrace = CompareTrace ?? Array.Empty<TraceSample>();
        if (baseTrace.Length < 5 && compareTrace.Length < 5)
        {
            var empty = new FormattedText("Sem traço gravado para esta volta", culture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 12, Muted, dpi);
            dc.DrawText(empty, new Point((width - empty.Width) / 2, (height - empty.Height) / 2));
            return;
        }

        const double left = 38, right = 8, top = 8, bottom = 20;
        var plotW = Math.Max(10, width - left - right);
        var plotH = Math.Max(10, height - top - bottom);

        var maxSpeed = Math.Max(baseTrace.DefaultIfEmpty().Max(s => s?.SpeedKmh ?? 0), compareTrace.DefaultIfEmpty().Max(s => s?.SpeedKmh ?? 0));
        maxSpeed = Math.Ceiling(maxSpeed / 50.0) * 50.0;
        if (maxSpeed < 100) maxSpeed = 100;

        // grade de velocidade (4 linhas) + rótulos
        var gridPen = new Pen(Grid, 1);
        for (var i = 0; i <= 4; i++)
        {
            var value = maxSpeed * i / 4.0;
            var y = top + plotH - plotH * i / 4.0;
            dc.DrawLine(gridPen, new Point(left, y), new Point(left + plotW, y));
            var label = new FormattedText(value.ToString("0", culture), culture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 10, Muted, dpi);
            dc.DrawText(label, new Point(left - label.Width - 4, y - label.Height / 2));
        }

        // linhas de distância a cada 25%
        for (var i = 0; i <= 4; i++)
        {
            var x = left + plotW * i / 4.0;
            dc.DrawLine(gridPen, new Point(x, top), new Point(x, top + plotH));
            var label = new FormattedText($"{i * 25}%", culture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 10, Muted, dpi);
            dc.DrawText(label, new Point(x - label.Width / 2, top + plotH + 4));
        }

        // barras de freio na faixa de baixo (mesma linha de base do gráfico)
        var brakeH = 10.0;
        var brakeBaseY = top + plotH - brakeH;
        DrawBrakeBars(dc, baseTrace, BaseBrake, left, plotW, brakeBaseY, brakeH);
        DrawBrakeBars(dc, compareTrace, CompareBrake, left, plotW, brakeBaseY, brakeH);

        DrawSpeed(dc, baseTrace, BaseSpeed, left, top, plotW, plotH, maxSpeed, 1.6);
        DrawSpeed(dc, compareTrace, CompareSpeed, left, top, plotW, plotH, maxSpeed, 2.0);
    }

    private static void DrawSpeed(DrawingContext dc, TraceSample[] trace, Brush brush, double left, double top, double plotW, double plotH, double maxSpeed, double thickness)
    {
        if (trace.Length < 2) return;
        var pen = new Pen(brush, thickness) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            var open = false;
            for (var i = 0; i < trace.Length; i++)
            {
                var s = trace[i];
                var x = left + plotW * Math.Clamp(s.Pct, 0, 1);
                var y = top + plotH * (1 - Math.Clamp(s.SpeedKmh / maxSpeed, 0, 1));
                if (!open || (i > 0 && trace[i - 1].Pct > s.Pct + 0.5))
                {
                    ctx.BeginFigure(new Point(x, y), false, false);
                    open = true;
                }
                else
                {
                    ctx.LineTo(new Point(x, y), true, true);
                }
            }
        }

        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    private static void DrawBrakeBars(DrawingContext dc, TraceSample[] trace, Brush brush, double left, double plotW, double baseY, double height)
    {
        if (trace.Length < 2) return;
        for (var i = 1; i < trace.Length; i++)
        {
            var a = trace[i - 1];
            var b = trace[i];
            if (b.Pct < a.Pct - 0.5) continue;
            var brake = Math.Max(a.Brake, b.Brake);
            if (brake < 0.05) continue;
            var x1 = left + plotW * Math.Clamp(a.Pct, 0, 1);
            var x2 = left + plotW * Math.Clamp(b.Pct, 0, 1);
            var h = height * Math.Clamp(brake, 0.15, 1);
            dc.DrawRectangle(brush, null, new Rect(x1, baseY + (height - h), Math.Max(1.0, x2 - x1), h));
        }
    }
}
