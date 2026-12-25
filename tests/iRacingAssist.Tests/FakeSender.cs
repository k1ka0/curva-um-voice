using iRacingAssist.Core.Commands;

namespace iRacingAssist.Tests;

internal sealed class FakeSender : ICarCommandSender
{
    public List<(CarCommandKind Kind, int Value)> PitCommands { get; } = new();
    public int? LastChatSlot { get; private set; }
    public List<int> TelemCommands { get; } = new();
    public List<(int Mode, int CarIndex)> ReloadTextureCalls { get; } = new();
    public bool IsDemo => true;
    public bool Accept { get; set; } = true;

    public (CarCommandKind Kind, int Value) LastPit => PitCommands.Count == 0 ? default : PitCommands[^1];

    public bool SendPitCommand(CarCommandKind kind, int value)
    {
        if (!Accept) return false;
        PitCommands.Add((kind, value));
        return true;
    }

    public bool SendChatMacro(int zeroBasedSlot)
    {
        if (!Accept) return false;
        LastChatSlot = zeroBasedSlot;
        return true;
    }

    public bool SendTelemCommand(int mode)
    {
        if (!Accept) return false;
        TelemCommands.Add(mode);
        return true;
    }

    public bool SendReloadTextures(int mode, int carIndex = 0)
    {
        if (!Accept) return false;
        ReloadTextureCalls.Add((mode, carIndex));
        return true;
    }
}

internal static class TestExtensions
{
    /// <summary>Executa um efeito colateral e devolve o proprio objeto (para encadear em testes).</summary>
    public static T Also<T>(this T value, Action<T> action)
    {
        action(value);
        return value;
    }
}
