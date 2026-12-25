using System.Windows;
using System.Windows.Threading;
using iRacingAssist.Desktop.Services;

namespace iRacingAssist.Desktop;

public partial class App : Application
{
    private AppHost? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        iRacingAssist.Core.Config.AppPaths.MigrateLegacyIfNeeded();

        var options = StartOptions.Parse(e.Args);
        if (!string.IsNullOrWhiteSpace(options.ImportIbtPath))
        {
            var code = IbtCli.Run(options.ImportIbtPath);
            Shutdown(code);
            return;
        }

        if (options.Diagnostico)
        {
            var text = DiagnosticReport.Build(null, iRacingAssist.Core.Config.AppConfig.Load());
            var file = DiagnosticReport.Save(text);
            Console.Out.Write(text);
            Console.Out.WriteLine($"Arquivo: {file}");
            Shutdown(0);
            return;
        }

        _host = new AppHost(options);
        DispatcherUnhandledException += OnUnhandled;

        var window = new MainWindow(_host);
        MainWindow = window;
        window.Show();
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _host?.Logger.Error(e.Exception, "Erro não tratado na interface");
        e.Handled = true;
        MessageBox.Show($"Erro inesperado: {e.Exception.Message}", "iRacing Assist AI",
            MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        base.OnExit(e);
    }
}
