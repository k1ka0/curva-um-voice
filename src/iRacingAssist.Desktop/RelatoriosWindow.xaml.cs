using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Config;
using iRacingAssist.Core.Formatting;
using iRacingAssist.Core.Telemetry;
using iRacingAssist.Desktop.Services;
using iRacingAssist.Desktop.Theme;
using iRacingAssist.History;

namespace iRacingAssist.Desktop;

/// <summary>Janela Relatórios: lista as sessões gravadas e mostra a análise por curva, traçado e gráficos.</summary>
public partial class RelatoriosWindow : Window
{
    private readonly AppHost _host;
    private HistorySession? _session;
    private IReadOnlyList<LapRecord> _laps = Array.Empty<LapRecord>();
    private List<LapRecord> _candidates = new();   // voltas validas com curvas (para base e comparacao)
    private int _baseIndex;
    private int _compareIndex;

    private static readonly CultureInfo PtBr = RaceFormat.PtBr;
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));
    private static readonly Brush Bad = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
    private static readonly Brush Ok = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));

    public RelatoriosWindow(AppHost host)
    {
        InitializeComponent();
        _host = host;
        SourceInitialized += (_, _) => WindowTheme.ApplyDark(this);
        LoadSessions();
    }

    private void LoadSessions()
    {
        Sessoes.Items.Clear();
        var history = _host.History;
        if (history is null)
        {
            ListaInfo.Text = "Histórico desligado. Ligue em Configuração > Estratégia e dados > Histórico de voltas para os relatórios serem guardados.";
            return;
        }

        var list = history.ListSessions(200);
        if (list.Count == 0)
        {
            ListaInfo.Text = "Nenhuma sessão gravada ainda. Entre na pista (ou rode o modo demonstração) e complete voltas — cada sessão fica salva aqui com evento, carro, pista e hora.";
            return;
        }

        foreach (var s in list)
        {
            var kind = KindOf(s.SessionKind);
            var demo = s.SimMode.Contains("Demo", StringComparison.OrdinalIgnoreCase) ? " · DEMO" : "";
            var best = s.BestLapSec is { } b ? RaceFormat.LapTime(b) : "sem volta válida";
            var title = new TextBlock { Text = $"{RaceFormat.SessionKindText(kind)} — {(string.IsNullOrWhiteSpace(s.Track) ? "pista?" : s.Track)}{demo}", FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = (Brush)Application.Current.Resources["TextBrush"] };
            var sub = new TextBlock
            {
                Text = $"{s.StartedAt.ToLocalTime():dd/MM HH:mm} · {(string.IsNullOrWhiteSpace(s.Car) ? "carro?" : s.Car)}\n{s.Laps} volta(s) · melhor {best}",
                FontSize = 11.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0),
            };
            var stack = new StackPanel();
            stack.Children.Add(title);
            stack.Children.Add(sub);
            var item = new ListBoxItem { Content = stack, Tag = s };
            Sessoes.Items.Add(item);
        }

        Sessoes.SelectedIndex = 0;
    }

    private static SessionKind KindOf(string text) =>
        Enum.TryParse<SessionKind>(text, true, out var kind) ? kind : SessionKind.Unknown;

    private void Sessoes_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Sessoes.SelectedItem is ListBoxItem { Tag: HistorySession session })
        {
            LoadSession(session);
        }
    }

    private void LoadSession(HistorySession session)
    {
        _session = session;
        var history = _host.History;
        if (history is null) return;
        _laps = history.LoadSessionLaps(session.Id);
        _candidates = _laps.Where(l => l.Valid && l.LapTimeSec > 0 && l.Corners.Length > 0).OrderBy(l => l.LapTimeSec).ToList();
        if (_candidates.Count == 0)
        {
            _candidates = _laps.Where(l => l.LapTimeSec > 0).OrderBy(l => l.LapTimeSec).ToList();
        }

        _baseIndex = 0;
        // compara por padrao com a ultima volta valida com curvas (e nao com a base)
        _compareIndex = Math.Max(0, _candidates.FindLastIndex(l => l.Valid && l.Corners.Length > 0 && !ReferenceEquals(l, _candidates[0])));
        if (_candidates.Count > 0 && _compareIndex == 0 && _candidates.Count > 1) _compareIndex = 1;
        UpdateDetail();
    }

    private LapRecord? BaseLap => _candidates.Count > 0 ? _candidates[Math.Clamp(_baseIndex, 0, _candidates.Count - 1)] : null;

    private LapRecord? CompareLap => _candidates.Count > 0 ? _candidates[Math.Clamp(_compareIndex, 0, _candidates.Count - 1)] : null;

    private void BasePrev_Click(object sender, RoutedEventArgs e) => CycleBase(1);
    private void BaseNext_Click(object sender, RoutedEventArgs e) => CycleBase(-1);
    private void ComparePrev_Click(object sender, RoutedEventArgs e) => CycleCompare(1);
    private void CompareNext_Click(object sender, RoutedEventArgs e) => CycleCompare(-1);

    private void CycleBase(int direction)
    {
        if (_candidates.Count < 2) return;
        _baseIndex = (_baseIndex + direction + _candidates.Count) % _candidates.Count;
        UpdateDetail();
    }

    private void CycleCompare(int direction)
    {
        if (_candidates.Count < 2) return;
        _compareIndex = (_compareIndex + direction + _candidates.Count) % _candidates.Count;
        UpdateDetail();
    }

    private void UpdateDetail()
    {
        Tabela.Children.Clear();
        Tabela.RowDefinitions.Clear();
        Tabela.ColumnDefinitions.Clear();
        Melhorar.Children.Clear();
        StatusText.Text = "";
        VazioText.Visibility = Visibility.Collapsed;
        if (_session is null) return;

        var kind = KindOf(_session.SessionKind);
        TituloSessao.Text = CornerReportBuilder.SessionName(_session.Track, _session.Car, kind, _session.StartedAt);

        var withTime = _laps.Where(l => l.LapTimeSec > 0).ToList();
        var valid = withTime.Where(l => l.Valid).ToList();
        var best = DrivingPerformanceAnalyzer.BestValid(withTime);
        var ideal = DrivingPerformanceAnalyzer.IdealLap(withTime);
        var fuelLaps = valid.Where(l => l.FuelUsedLiters is > 0.01).ToList();
        var stats = new List<string>
        {
            $"{withTime.Count} volta(s) (válidas: {valid.Count})",
            best is null ? "sem melhor volta" : $"melhor {RaceFormat.LapTime(best.LapTimeSec)} (volta {best.LapNumber})",
        };
        if (ideal.HasData) stats.Add($"ideal {RaceFormat.LapTime(ideal.IdealTimeSec)}");
        if (fuelLaps.Count > 0) stats.Add($"{fuelLaps.Average(l => l.FuelUsedLiters!.Value).ToString("0.00", PtBr)} L/volta");
        StatsSessao.Text = string.Join(" · ", stats);

        var baseLap = BaseLap;
        var compareLap = CompareLap;
        if (baseLap is null)
        {
            MelhoresTrecho.Text = "";
            VazioText.Text = "Esta sessão não tem voltas com traço detalhado para análise por curva (voltas gravadas antes desta versão ou sessão curta demais).";
            VazioText.Visibility = Visibility.Visible;
            Tracado.BaseTrace = Array.Empty<TraceSample>();
            Tracado.CompareTrace = Array.Empty<TraceSample>();
            Tracado.Corners = Array.Empty<CornerStat>();
            Delta.Comparison = null;
            Grafico.BaseTrace = Array.Empty<TraceSample>();
            Grafico.CompareTrace = Array.Empty<TraceSample>();
            BaseText.Text = CompareText.Text = "—";
            return;
        }

        var bestPerCorner = CornerAnalyzer.BestPerCorner(_laps);
        MelhoresTrecho.Text = bestPerCorner.Count > 0
            ? "Melhores tempos por trecho (sessão): " + string.Join(" · ", bestPerCorner.Select(b => $"C{b.CornerIndex} {b.BestTimeSec.ToString("0.00", PtBr)} s (v{b.LapNumber})"))
            : "";

        BaseText.Text = $"Volta {baseLap.LapNumber} — {RaceFormat.LapTime(baseLap.LapTimeSec)}";
        CompareText.Text = compareLap is null ? "—" : ReferenceEquals(compareLap, baseLap) ? $"Volta {compareLap.LapNumber} (= base)" : $"Volta {compareLap.LapNumber} — {RaceFormat.LapTime(compareLap.LapTimeSec)}";
        CompareText.Foreground = compareLap is not null && !ReferenceEquals(compareLap, baseLap) && compareLap.LapTimeSec > baseLap.LapTimeSec ? Bad : (Brush)Application.Current.Resources["TextBrush"];

        Tracado.BaseTrace = baseLap.Trace;
        Tracado.Corners = baseLap.Corners;
        Tracado.CompareTrace = compareLap?.Trace ?? Array.Empty<TraceSample>();
        Grafico.BaseTrace = baseLap.Trace;
        Grafico.CompareTrace = compareLap?.Trace ?? Array.Empty<TraceSample>();
        Delta.Comparison = compareLap is not null && !ReferenceEquals(compareLap, baseLap)
            ? LapTraceComparer.Compare(baseLap.Trace, compareLap.Trace)
            : null;

        if (baseLap.Corners.Length == 0)
        {
            VazioText.Text = "A volta base não tem curvas detectadas (sem freadas registradas).";
            VazioText.Visibility = Visibility.Visible;
            return;
        }

        BuildTable(baseLap, compareLap);
        BuildImprovements(baseLap, compareLap);
    }

    private void BuildTable(LapRecord baseLap, LapRecord? compareLap)
    {
        var cols = new (string Title, double Width, bool Star)[]
        {
            ("CURVA", 44, false), ("FREADA", 104, false), ("ENTRADA", 62, false), ("ÁPICE", 54, false), ("SAÍDA", 54, false),
            ("TRECHO", 64, false), ("MELHOR", 60, false), ("Δ", 66, false), ("OBSERVAÇÃO", 0, true),
        };
        foreach (var c in cols)
        {
            Tabela.ColumnDefinitions.Add(new ColumnDefinition { Width = c.Star ? new GridLength(1, GridUnitType.Star) : new GridLength(c.Width) });
        }

        var textBrush = (Brush)Application.Current.Resources["TextBrush"];
        AddRow(0, cols, cols.Select(c => c.Title).ToArray(), Muted, 10.5, FontWeights.SemiBold, null);

        var deltas = compareLap is not null && !ReferenceEquals(compareLap, baseLap)
            ? CornerAnalyzer.Compare(baseLap, compareLap)
            : null;
        var bestPer = CornerAnalyzer.BestPerCorner(_laps).ToDictionary(b => b.CornerIndex);

        var row = 1;
        if (deltas is not null)
        {
            foreach (var d in deltas)
            {
                var lap = d.Lap;
                var cells = new[]
                {
                    $"C{d.CornerIndex}",
                    d.Matched ? $"{lap!.BrakeStartMeters.ToString("0", PtBr)} m · {lap.BrakeTimeSec.ToString("0.00", PtBr)} s" : "—",
                    d.Matched ? $"{lap!.EntrySpeedKmh.ToString("0", PtBr)}" : "—",
                    d.Matched ? $"{lap!.ApexSpeedKmh.ToString("0", PtBr)}" : "—",
                    d.Matched ? $"{lap!.ExitSpeedKmh.ToString("0", PtBr)}" : "—",
                    d.Matched ? $"{lap!.TimeSec.ToString("0.00", PtBr)} s" : "—",
                    bestPer.TryGetValue(d.CornerIndex, out var b) ? $"{b.BestTimeSec.ToString("0.00", PtBr)} s" : "—",
                    d.Matched ? $"{(d.DeltaTimeSec >= 0 ? "+" : "")}{d.DeltaTimeSec.ToString("0.000", PtBr)} s" : "—",
                    d.Note,
                };
                var deltaBrush = !d.Matched ? Muted : d.DeltaTimeSec > 0.005 ? Bad : d.DeltaTimeSec < -0.005 ? Ok : Muted;
                AddRow(row++, cols, cells, textBrush, 11.5, FontWeights.Normal, deltaBrush, noteIndex: 8);
            }
        }
        else
        {
            foreach (var corner in baseLap.Corners)
            {
                var cells = new[]
                {
                    $"C{corner.Index}",
                    $"{corner.BrakeStartMeters.ToString("0", PtBr)} m · {corner.BrakeTimeSec.ToString("0.00", PtBr)} s",
                    corner.EntrySpeedKmh.ToString("0", PtBr),
                    corner.ApexSpeedKmh.ToString("0", PtBr),
                    corner.ExitSpeedKmh.ToString("0", PtBr),
                    $"{corner.TimeSec.ToString("0.00", PtBr)} s",
                    bestPer.TryGetValue(corner.Index, out var b) ? $"{b.BestTimeSec.ToString("0.00", PtBr)} s" : "—",
                    "—",
                    "volta base (escolha outra em Comparar com para ver o Δ)",
                };
                AddRow(row++, cols, cells, textBrush, 11.5, FontWeights.Normal, Muted);
            }
        }
    }

    private void AddRow(int row, (string Title, double Width, bool Star)[] cols, string[] cells, Brush foreground, double fontSize, FontWeight weight, Brush? deltaBrush, int noteIndex = -1)
    {
        Tabela.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var i = 0; i < cells.Length; i++)
        {
            var tb = new TextBlock
            {
                Text = cells[i],
                FontSize = fontSize,
                FontWeight = weight,
                Foreground = i == 7 && deltaBrush is not null ? deltaBrush : foreground,
                Margin = new Thickness(0, i == noteIndex ? 3 : 3, 8, 3),
                TextWrapping = i == cells.Length - 1 ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextTrimming = i == cells.Length - 1 ? TextTrimming.None : TextTrimming.CharacterEllipsis,
                ToolTip = i == cells.Length - 1 ? cells[i] : null,
            };
            Grid.SetRow(tb, row);
            Grid.SetColumn(tb, i);
            Tabela.Children.Add(tb);
        }
    }

    private void BuildImprovements(LapRecord baseLap, LapRecord? compareLap)
    {
        if (compareLap is null || ReferenceEquals(compareLap, baseLap))
        {
            AddNote("Escolha em \"Comparar com\" uma volta diferente da base para ver onde você está perdendo tempo.");
            return;
        }

        var comparison = LapTraceComparer.Compare(baseLap.Trace, compareLap.Trace);
        if (comparison.Available) AddNote(comparison.Summary);

        var deltas = CornerAnalyzer.Compare(baseLap, compareLap);
        var losses = deltas.Where(d => d.Matched && d.DeltaTimeSec > 0.005).OrderByDescending(d => d.DeltaTimeSec).ToList();
        if (losses.Count == 0)
        {
            if (!comparison.Available) AddNote("Nenhuma curva mais lenta que a volta base nesta comparação — a diferença total veio de trechos sem freada ou do traçado entre curvas.");
            return;
        }

        var rank = 1;
        var textBrush = (Brush)Application.Current.Resources["TextBrush"];
        foreach (var loss in losses.Take(6))
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            sp.Children.Add(new TextBlock { Text = $"{rank++}. ", FontSize = 12.5, Foreground = Muted, Width = 18 });
            sp.Children.Add(new TextBlock { Text = $"C{loss.CornerIndex}", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = textBrush, Width = 34 });
            sp.Children.Add(new TextBlock { Text = $"({(loss.ApexPct * 100).ToString("0.0", PtBr)}%)", FontSize = 12, Foreground = Muted, Width = 66 });
            sp.Children.Add(new TextBlock { Text = $"+{loss.DeltaTimeSec.ToString("0.00", PtBr)} s", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Bad, Width = 74 });
            sp.Children.Add(new TextBlock { Text = loss.Note, FontSize = 12.5, Foreground = textBrush, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 });
            Melhorar.Children.Add(sp);
        }
    }

    private void AddNote(string text)
    {
        Melhorar.Children.Add(new TextBlock { Text = text, FontSize = 12.5, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
    }

    private void Salvar_Click(object sender, RoutedEventArgs e)
    {
        if (_session is null || _laps.Count == 0 || BaseLap is null)
        {
            StatusText.Text = "Nada para salvar: selecione uma sessão com voltas.";
            return;
        }

        try
        {
            var md = CornerReportBuilder.BuildMarkdown(_session.Track, _session.Car, KindOf(_session.SessionKind), _session.StartedAt, _laps, BaseLap, CompareLap);
            if (CompareLap is not null && !ReferenceEquals(CompareLap, BaseLap))
            {
                var cmp = LapTraceComparer.Compare(BaseLap!.Trace, CompareLap.Trace);
                if (cmp.Available) md += "\n## Delta por distância\n\n" + cmp.Summary + "\n";
            }
            Directory.CreateDirectory(AppPaths.ReportsDirectory);
            var safeTrack = string.Join("-", _session.Track.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Replace(' ', '-');
            if (safeTrack.Length == 0) safeTrack = "pista";
            var file = Path.Combine(AppPaths.ReportsDirectory, $"relatorio-{safeTrack}-{DateTime.Now:yyyyMMdd-HHmmss}.md");
            File.WriteAllText(file, md);
            StatusText.Text = $"Relatório salvo em {file}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Falha ao salvar: {ex.Message}";
        }
    }

    private void Fechar_Click(object sender, RoutedEventArgs e) => Close();
}
