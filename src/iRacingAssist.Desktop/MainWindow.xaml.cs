using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using iRacingAssist.Desktop.Services;
using iRacingAssist.Desktop.Theme;
using iRacingAssist.Desktop.ViewModels;

namespace iRacingAssist.Desktop;

public partial class MainWindow : Window
{
    private const int HotkeyId = 0x4153;
    private const int WmHotkey = 0x0312;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModNoRepeat = 0x4000;
    private const uint VkE = 0x45;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly MainViewModel _vm;
    private HwndSource? _source;
    private bool _hotkeyRegistered;

    public MainWindow(AppHost host)
    {
        InitializeComponent();
        _vm = new MainViewModel(host);
        DataContext = _vm;
        SourceInitialized += OnSourceInitialized;
        Closed += OnClosed;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        WindowTheme.ApplyDark(this);
        _source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        if (_source is not null)
        {
            _source.AddHook(WndProc);
            _hotkeyRegistered = RegisterHotKey(_source.Handle, HotkeyId, ModControl | ModShift | ModNoRepeat, VkE);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            _vm.ToggleListening();
            handled = true;
        }

        return IntPtr.Zero;
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_source is not null)
        {
            if (_hotkeyRegistered) UnregisterHotKey(_source.Handle, HotkeyId);
            _source.RemoveHook(WndProc);
            _source = null;
        }

        _vm.Dispose();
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
