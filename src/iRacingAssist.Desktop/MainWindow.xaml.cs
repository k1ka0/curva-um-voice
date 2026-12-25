using System.Windows;
using System.Windows.Input;
using iRacingAssist.Desktop.Services;
using iRacingAssist.Desktop.Theme;
using iRacingAssist.Desktop.ViewModels;

namespace iRacingAssist.Desktop;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow(AppHost host)
    {
        InitializeComponent();
        _vm = new MainViewModel(host);
        DataContext = _vm;
        SourceInitialized += (_, _) => WindowTheme.ApplyDark(this);
        Closed += (_, _) => _vm.Dispose();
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
