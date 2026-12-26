using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace iRacingAssist.Desktop;

/// <summary>
/// Legenda flutuante sobre o jogo (overlay): janela WPF transparente, sempre no topo, que NAO
/// rouba o foco (WS_EX_NOACTIVATE) e nao aparece na barra de tarefas/ALT+TAB (tool window).
/// Mostra a linha do plano, a ultima resposta/alerta e o status (sessao/posicao/relativos).
/// Posicao configurável: presets (cantos/centro, ver OverlayLayout) numa tela escolhida, ou
/// Personalizada: arrastar com o mouse guarda as coordenadas (evento Moved).
/// Nao usa teclas nem toca em nada do simulador — e so uma janela por cima.
/// </summary>
public partial class OverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExAppWindow = 0x00040000;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExTransparent = 0x00000020;

    private string _position = OverlayLayout.Default;
    private int _screenIndex;
    private double _customX;
    private double _customY;
    private bool _clickThrough;

    public OverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => ApplyWindowStyles();
        SizeChanged += (_, _) => { if (_position != OverlayLayout.Custom) PlaceNow(); };
        Loaded += (_, _) => PlaceNow();
    }

    /// <summary>Disparado quando o piloto arrasta a legenda: guarda a posicao (vira "Personalizada").</summary>
    public event Action<int, int>? Moved;

    /// <summary>Modo click-through (o mouse atravessa a legenda) — util quando ela fica no meio da visao.</summary>
    public bool ClickThrough
    {
        get => _clickThrough;
        set
        {
            if (_clickThrough == value) return;
            _clickThrough = value;
            ApplyWindowStyles();
        }
    }

    /// <summary>
    /// Posicao escolhida: preset de OverlayLayout (Inferior centro, Superior direita…), indice do
    /// monitor (0 = primeiro da lista de Monitors, principal primeiro) e coordenadas da Personalizada.
    /// </summary>
    public void ApplyPlacement(string? position, int screenIndex, double customX, double customY)
    {
        _position = OverlayLayout.Normalize(position);
        _screenIndex = Math.Max(0, screenIndex);
        _customX = customX;
        _customY = customY;
        PlaceNow();
    }

    public void SetContent(string? plan, string? answer, string? status)
    {
        PlanLine.Text = plan ?? "";
        PlanLine.Visibility = string.IsNullOrWhiteSpace(plan) ? Visibility.Collapsed : Visibility.Visible;
        AnswerLine.Text = answer ?? "";
        AnswerLine.Visibility = string.IsNullOrWhiteSpace(answer) ? Visibility.Collapsed : Visibility.Visible;
        StatusLine.Text = status ?? "";
        StatusLine.Visibility = string.IsNullOrWhiteSpace(status) ? Visibility.Collapsed : Visibility.Visible;
        if (_position != OverlayLayout.Custom) PlaceNow();
    }

    /// <summary>Coloca a janela conforme o preset/tela/personalizada. Area em DIPs: o WorkArea do monitor escolhido (ou a tela virtual inteira, na Personalizada).</summary>
    private void PlaceNow()
    {
        var width = ActualWidth > 0 ? ActualWidth : Width;
        var height = ActualHeight > 0 ? ActualHeight : Math.Max(Height, 48);
        if (double.IsNaN(width) || width <= 0) width = 600;
        if (double.IsNaN(height) || height <= 0) height = 48;

        double areaLeft, areaTop, areaWidth, areaHeight;
        if (_position == OverlayLayout.Custom)
        {
            areaLeft = SystemParameters.VirtualScreenLeft;
            areaTop = SystemParameters.VirtualScreenTop;
            areaWidth = SystemParameters.VirtualScreenWidth;
            areaHeight = SystemParameters.VirtualScreenHeight;
        }
        else
        {
            var monitors = Monitors.All();
            if (monitors.Count == 0)
            {
                areaLeft = SystemParameters.WorkArea.Left;
                areaTop = SystemParameters.WorkArea.Top;
                areaWidth = SystemParameters.WorkArea.Width;
                areaHeight = SystemParameters.WorkArea.Height;
            }
            else
            {
                var monitor = monitors[Math.Min(_screenIndex, monitors.Count - 1)];
                var scale = DipScale(monitors);
                areaLeft = monitor.WorkX * scale;
                areaTop = monitor.WorkY * scale;
                areaWidth = monitor.WorkWidth * scale;
                areaHeight = monitor.WorkHeight * scale;
            }
        }

        var (left, top) = OverlayLayout.Place(_position, areaLeft, areaTop, areaWidth, areaHeight, width, height, _customX, _customY);
        Left = left;
        Top = top;
    }

    /// <summary>Fator pixels fisicos -> DIPs (WPF e system-DPI-aware): razao entre a tela principal em DIPs e em pixels.</summary>
    private static double DipScale(IReadOnlyList<MonitorRect> monitors)
    {
        var primary = monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
        if (primary.Width <= 0) return 1.0;
        var scale = SystemParameters.PrimaryScreenWidth / primary.Width;
        return scale is > 0.5 and < 3 ? scale : 1.0;
    }

    private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_clickThrough) return;
        try
        {
            DragMove();
            _position = OverlayLayout.Custom;
            _customX = Left;
            _customY = Top;
            Moved?.Invoke((int)Math.Round(Left), (int)Math.Round(Top));
        }
        catch (InvalidOperationException)
        {
            // botao ja solto
        }
    }

    private void ApplyWindowStyles()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        var style = GetWindowLong(handle, GwlExStyle);
        style = (style | WsExToolWindow | WsExNoActivate) & ~WsExAppWindow;
        if (_clickThrough) style |= WsExTransparent;
        else style &= ~WsExTransparent;
        SetWindowLong(handle, GwlExStyle, style);
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
}
