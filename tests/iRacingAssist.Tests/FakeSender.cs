using iRacingAssist.Core.Commands;

namespace iRacingAssist.Tests;

internal sealed class FakeSender : ICarCommandSender
{
    public List<(CarCommandKind Kind, int Value)> PitCommands { get; } = new();
    public int? LastChatSlot { get; private set; }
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
