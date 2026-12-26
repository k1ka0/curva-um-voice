using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;
using System.Windows.Input;
using iRacingAssist.Desktop.Services;
using iRacingAssist.Desktop.Theme;
using iRacingAssist.Desktop.ViewModels;

namespace iRacingAssist.Desktop;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly AppHost _hostRef;

    public MainWindow(AppHost host)
    {
        _hostRef = host;
        InitializeComponent();
        _vm = new MainViewModel(host);
        DataContext = _vm;
        _vm.PropertyChanged += OnViewModelPropertyChanged;
        SourceInitialized += (_, _) => WindowTheme.ApplyDark(this);
        Loaded += (_, _) => ApplyWindowState();
        Closed += (_, _) => _vm.Dispose();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.WindowWidth) or nameof(MainViewModel.WindowHeight)
            or nameof(MainViewModel.WindowMinWidth) or nameof(MainViewModel.WindowMinHeight)
            or nameof(MainViewModel.WindowTopmost) or nameof(MainViewModel.WindowResizeMode))
        {
            ApplyWindowState();
        }
    }

    /// <summary>Aplica o tamanho normal ou o modo compacto (o ViewModel decide; a janela obedece).</summary>
    private void ApplyWindowState()
    {
        MinWidth = _vm.WindowMinWidth;
        MinHeight = _vm.WindowMinHeight;
        Topmost = _vm.WindowTopmost;
        ResizeMode = _vm.WindowResizeMode;
        Width = _vm.WindowWidth;
        Height = _vm.WindowHeight;
    }

    private void Comandos_Click(object sender, RoutedEventArgs e)
    {
        var window = new ComandosWindow(_hostRef.Macros) { Owner = this };
        window.ShowDialog();
    }

    private void Relatorios_Click(object sender, RoutedEventArgs e)
    {
        var window = new RelatoriosWindow(_hostRef) { Owner = this };
        window.ShowDialog();
    }

    private void Kick_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // navegador indisponivel: ignora
        }

        e.Handled = true;
    }

    private void Configuracao_Click(object sender, RoutedEventArgs e)
    {
        var window = new SettingsWindow(_hostRef) { Owner = this };
        window.ShowDialog();
        _vm.RefreshFromHost();
    }

    private void QuestionBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            _vm.Ask(_vm.QuestionText);
            e.Handled = true;
        }
    }
}
