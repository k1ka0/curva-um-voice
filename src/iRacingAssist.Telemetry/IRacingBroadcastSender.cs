using System.Runtime.InteropServices;
using iRacingAssist.Core.Commands;

namespace iRacingAssist.Telemetry;

/// <summary>
/// Envio de comandos pelo broadcast oficial do iRacing:
/// RegisterWindowMessage("IRSDK_BROADCASTMSG") + SendNotifyMessage(HWND_BROADCAST).
/// Codificacao conferida na fonte do pyirsdk:
///   wParam = broadcast_type | (var1 &lt;&lt; 16)   lParam = var2 | (var3 &lt;&lt; 16)
///   chat_command = 8 (var1 = modo macro 0, var2 = indice 0..14)
///   pit_command  = 9 (var1 = irsdk_PitCommandMode, var2 = parametro)
/// Fire-and-forget: o simulador nao devolve nada; a confirmacao e pela telemetria.
/// </summary>
public sealed class IRacingBroadcastSender : ICarCommandSender
{
    private const int HwndBroadcast = 0xFFFF;
    private const int MsgReloadTextures = 7;
    private const int MsgChatCommand = 8;
    private const int MsgPitCommand = 9;
    private const int MsgTelemCommand = 10;
    private const int ChatModeMacro = 0;

    private uint _messageId;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessageW(string lpString);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendNotifyMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    public bool IsDemo => false;

    public bool SendPitCommand(CarCommandKind kind, int value) => Send(MsgPitCommand, (int)kind, value);

    public bool SendChatMacro(int zeroBasedSlot) => Send(MsgChatCommand, ChatModeMacro, zeroBasedSlot);

    /// <summary>irsdk_BroadcastTelemCommand: var1 = irsdk_TelemCommandMode (stop 0, start 1, restart 2).</summary>
    public bool SendTelemCommand(int mode) => Send(MsgTelemCommand, mode, 0);

    /// <summary>irsdk_BroadcastReloadTextures: var1 = irsdk_ReloadTexturesMode (all 0, car 1), var2 = carIdx.</summary>
    public bool SendReloadTextures(int mode, int carIndex = 0) => Send(MsgReloadTextures, mode, carIndex);

    public bool Send(int broadcastType, int var1, int var2, int var3 = 0)
    {
        var messageId = EnsureMessageId();
        if (messageId == 0) return false;

        var (wParam, lParam) = Pack(broadcastType, var1, var2, var3);
        var result = SendNotifyMessageW(
            new IntPtr(HwndBroadcast),
            messageId,
            new IntPtr(unchecked((int)wParam)),
            new IntPtr(unchecked((int)lParam)));
        return result != IntPtr.Zero;
    }

    /// <summary>wParam = broadcast_type | (var1 &lt;&lt; 16); lParam = var2 | (var3 &lt;&lt; 16) — como no pyirsdk.</summary>
    public static (uint WParam, uint LParam) Pack(int broadcastType, int var1, int var2, int var3 = 0)
    {
        var wParam = (uint)(broadcastType & 0xFFFF) | ((uint)(var1 & 0xFFFF) << 16);
        var lParam = (uint)(var2 & 0xFFFF) | ((uint)(var3 & 0xFFFF) << 16);
        return (wParam, lParam);
    }

    private uint EnsureMessageId()
    {
        if (_messageId == 0)
        {
            _messageId = RegisterWindowMessageW("IRSDK_BROADCASTMSG");
        }

        return _messageId;
    }
}
