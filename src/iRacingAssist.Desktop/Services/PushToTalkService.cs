using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Input;
using iRacingAssist.Core.Config;

namespace iRacingAssist.Desktop.Services;

/// <summary>
/// Push-to-talk configuravel: tecla (hook global de teclado, com modificadores) ou botao de
/// joystick/volante (polling de 60 Hz pelo winmm). Segurar = escutar; soltar = parar.
/// Tambem captura a ligacao escolhida pelo usuario ("Pressione a tecla ou o botao... Esc cancela").
/// </summary>
public sealed class PushToTalkService : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const int VkEscape = 0x1B;
    private const int VkControl = 0x11, VkShift = 0x10, VkMenu = 0x12, VkLWin = 0x5B, VkRWin = 0x5C;

    private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookExW(int idHook, HookProc callback, IntPtr module, uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? moduleName);

    private readonly HookProc _hookProc;
    private readonly System.Threading.Timer _joystickTimer;
    private readonly Dictionary<int, uint> _lastButtons = new();
    private IntPtr _hook;
    private PttBinding _binding = PttBinding.None;
    private bool _pressed;
    private bool _capturing;
    private bool _disposed;
    private int _pollCount;
    private int _suppressUntilReleaseVk = -1;
    private bool _suppressJoystick;

    public PushToTalkService()
    {
        _hookProc = HookCallback;
        _joystickTimer = new System.Threading.Timer(_ => PollJoysticks(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public event Action? Pressed;
    public event Action? Released;
    public event Action<PttBinding>? CaptureCompleted;
    public event Action? CaptureCancelled;

    public PttBinding Binding => _binding;
    public bool IsCapturing => _capturing;
    public bool IsPressed => _pressed;

    /// <summary>Instala o hook global de teclado (chamar na thread da interface) e liga o polling do joystick.</summary>
    public void Install()
    {
        if (_disposed || _hook != IntPtr.Zero) return;
        _hook = SetWindowsHookExW(WhKeyboardLl, _hookProc, GetModuleHandleW(null), 0);
        _joystickTimer.Change(16, 16);
    }

    public void ApplyBinding(PttBinding binding)
    {
        _binding = binding ?? PttBinding.None;
        _lastButtons.Clear();
        _pollCount = 0;
        if (_binding.Kind == PttKind.Joystick && _binding.JoystickName.Length > 0)
        {
            ResolveJoystickIndex();
        }

        if (_pressed)
        {
            _pressed = false;
            Released?.Invoke();
        }
    }

    /// <summary>O indice do winmm muda conforme a ordem em que os aparelhos sao ligados: casa pelo nome.</summary>
    private void ResolveJoystickIndex()
    {
        var match = JoystickInput.List().FirstOrDefault(j => string.Equals(j.Name, _binding.JoystickName, StringComparison.OrdinalIgnoreCase));
        if (match is not null) _binding = _binding with { JoystickIndex = match.Index };
    }

    public void BeginCapture()
    {
        if (_pressed)
        {
            _pressed = false;
            Released?.Invoke();
        }

        _capturing = true;
        _lastButtons.Clear();
        foreach (var joystick in JoystickInput.List())
        {
            _lastButtons[joystick.Index] = JoystickInput.ReadButtons(joystick.Index);
        }
    }

    public void CancelCapture()
    {
        if (!_capturing) return;
        _capturing = false;
        CaptureCancelled?.Invoke();
    }

    private void CompleteCapture(PttBinding binding)
    {
        if (!_capturing) return;
        _capturing = false;
        if (binding.Kind == PttKind.Key)
        {
            // a tecla que definiu a ligacao ainda vai soltar (e repetir): nao disparar o PTT agora
            _suppressUntilReleaseVk = binding.VirtualKey;
        }
        else
        {
            _suppressJoystick = true;
        }

        CaptureCompleted?.Invoke(binding);
    }

    // ------------------------------------------------------------------ teclado

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var info = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
            var message = wParam.ToInt32();
            var down = message is WmKeyDown or WmSysKeyDown;
            var up = message is WmKeyUp or WmSysKeyUp;
            var vk = (int)info.VkCode;

            if (_capturing)
            {
                if (down && vk == VkEscape)
                {
                    CancelCapture();
                    return (IntPtr)1;
                }

                if (down && !IsModifier(vk))
                {
                    var chord = PttBinding.Key(
                        vk,
                        KeyName(vk),
                        ctrl: IsDown(VkControl),
                        shift: IsDown(VkShift),
                        alt: IsDown(VkMenu),
                        win: IsDown(VkLWin) || IsDown(VkRWin));
                    CompleteCapture(chord);
                    return (IntPtr)1;
                }

                return CallNextHookEx(_hook, nCode, wParam, lParam);
            }

            if (_suppressUntilReleaseVk >= 0)
            {
                // a tecla que definiu a ligacao ainda vai soltar (e repetir): nao disparar o PTT agora
                if (up) _suppressUntilReleaseVk = -1;
                return CallNextHookEx(_hook, nCode, wParam, lParam);
            }

            if (_binding.Kind == PttKind.Key)
            {
                if (down && !_pressed && _binding.MatchesKey(vk, IsDown(VkControl), IsDown(VkShift), IsDown(VkMenu), IsDown(VkLWin) || IsDown(VkRWin)))
                {
                    _pressed = true;
                    Pressed?.Invoke();
                }
                else if (up && _pressed && vk == _binding.VirtualKey)
                {
                    _pressed = false;
                    Released?.Invoke();
                }
            }
        }

        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private static bool IsDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    private static bool IsModifier(int vk) => vk is 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5 or VkLWin or VkRWin;

    private static string KeyName(int vk)
    {
        try
        {
            return FriendlyName(KeyInterop.KeyFromVirtualKey(vk));
        }
        catch (Exception)
        {
            return $"VK{vk:X2}";
        }
    }

    private static string FriendlyName(Key key) => key switch
    {
        Key.Up => "Seta para cima",
        Key.Down => "Seta para baixo",
        Key.Left => "Seta para a esquerda",
        Key.Right => "Seta para a direita",
        Key.Return => "Enter",
        Key.Escape => "Esc",
        Key.Space => "Espaço",
        Key.Back => "Backspace",
        Key.Next => "Page Down",
        Key.Prior => "Page Up",
        Key.Capital => "Caps Lock",
        Key.Snapshot => "Print Screen",
        Key.Scroll => "Scroll Lock",
        Key.LeftCtrl or Key.RightCtrl => "Ctrl",
        Key.LeftShift or Key.RightShift => "Shift",
        Key.LeftAlt or Key.RightAlt => "Alt",
        Key.D0 => "0",
        Key.D1 => "1",
        Key.D2 => "2",
        Key.D3 => "3",
        Key.D4 => "4",
        Key.D5 => "5",
        Key.D6 => "6",
        Key.D7 => "7",
        Key.D8 => "8",
        Key.D9 => "9",
        Key.OemMinus => "-",
        Key.OemPlus => "=",
        Key.OemComma => ",",
        Key.OemPeriod => ".",
        Key.OemQuestion => "/",
        Key.OemOpenBrackets => "[",
        Key.OemCloseBrackets => "]",
        Key.OemSemicolon => ";",
        Key.OemQuotes => "'",
        Key.OemTilde => "~",
        Key.OemPipe => "\\",
        Key.Add => "Num +",
        Key.Subtract => "Num -",
        Key.Multiply => "Num *",
        Key.Divide => "Num /",
        Key.Decimal => "Num .",
        _ => key.ToString(),
    };

    // ------------------------------------------------------------------ joystick

    private void PollJoysticks()
    {
        if (_disposed) return;

        try
        {
            if (_capturing)
            {
                foreach (var joystick in JoystickInput.List())
                {
                    var buttons = JoystickInput.ReadButtons(joystick.Index);
                    _lastButtons.TryGetValue(joystick.Index, out var previous);
                    _lastButtons[joystick.Index] = buttons;
                    var newBits = buttons & ~previous;
                    if (newBits == 0) continue;
                    CompleteCapture(PttBinding.Joystick(joystick.Name, joystick.Index, BitOperations.TrailingZeroCount(newBits)));
                    return;
                }

                return;
            }

            if (_binding.Kind != PttKind.Joystick) return;

            // religa o aparelho (ou troca de porta USB): re-resolve o indice pelo nome a cada ~2 s
            if (++_pollCount % 120 == 0 && _binding.JoystickName.Length > 0) ResolveJoystickIndex();

            var mask = JoystickInput.ReadButtons(_binding.JoystickIndex);
            var isDown = (mask & (1u << _binding.Button)) != 0;
            if (_suppressJoystick)
            {
                if (!isDown) _suppressJoystick = false;
                return;
            }

            if (isDown && !_pressed)
            {
                _pressed = true;
                Pressed?.Invoke();
            }
            else if (!isDown && _pressed)
            {
                _pressed = false;
                Released?.Invoke();
            }
        }
        catch (Exception)
        {
            // polling nunca derruba o app
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _joystickTimer.Dispose();
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }
}
