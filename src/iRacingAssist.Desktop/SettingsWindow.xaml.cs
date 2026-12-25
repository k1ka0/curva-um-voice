using System.Windows;
using iRacingAssist.Desktop.Services;
using iRacingAssist.Desktop.Theme;
using iRacingAssist.Desktop.ViewModels;

namespace iRacingAssist.Desktop;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _vm;

    public SettingsWindow(AppHost host)
    {
        InitializeComponent();
        _vm = new SettingsViewModel(host);
        DataContext = _vm;
        ApiKeyBox.Password = _vm.ApiKey;
        ApiKeyBox.PasswordChanged += (_, _) => _vm.ApiKey = ApiKeyBox.Password;
        SourceInitialized += (_, _) => WindowTheme.ApplyDark(this);
        Closed += (_, _) => _vm.Detach();
    }

    private void Fechar_Click(object sender, RoutedEventArgs e) => Close();
}
