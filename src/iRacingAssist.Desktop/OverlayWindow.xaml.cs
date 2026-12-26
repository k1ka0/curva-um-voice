using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace iRacingAssist.Desktop;

/// <summary>
/// Legenda flutuante sobre o jogo (overlay): janela WPF transparente, sempre no topo, que NAO
/// rouba o foco (WS_EX_NOACTIVATE) e nao aparece na barra de tarefas/ALT+TAB (tool window).
/// Mostra a linha do plano, a ultima resposta/alerta e o status (sessao/posicao/relativos).
/// Nao usa teclas nem toca em nada do simulador — e so uma janela por cima.
/// Posicao: centro inferior da tela; pode ser arrastada com o mouse (ai ela fica onde o piloto deixou).
/// </summary>
public partial class OverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExAppWindow = 0x00040000;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExTransparent = 0x00000020;

    private bool _userMoved;
    private bool _clickThrough;

    public OverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => ApplyWindowStyles();
        SizeChanged += (_, _) => { if (!_userMoved) PlaceDefault(); };
        Loaded += (_, _) => PlaceDefault();
    }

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

    public void SetContent(string? plan, string? answer, string? status)
    {
        PlanLine.Text = plan ?? "";
        PlanLine.Visibility = string.IsNullOrWhiteSpace(plan) ? Visibility.Collapsed : Visibility.Visible;
        AnswerLine.Text = answer ?? "";
        AnswerLine.Visibility = string.IsNullOrWhiteSpace(answer) ? Visibility.Collapsed : Visibility.Visible;
        StatusLine.Text = status ?? "";
        StatusLine.Visibility = string.IsNullOrWhiteSpace(status) ? Visibility.Collapsed : Visibility.Visible;
        if (!_userMoved) PlaceDefault();
    }

    private void PlaceDefault()
    {
        var work = SystemParameters.WorkArea;
        Left = work.Left + (work.Width - ActualWidth) / 2;
        Top = work.Bottom - ActualHeight - 96;
    }

    private void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_clickThrough) return;
        try
        {
            DragMove();
            _userMoved = true;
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
