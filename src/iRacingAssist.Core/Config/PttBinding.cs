using System.Text;

namespace iRacingAssist.Core.Config;

public enum PttKind
{
    None,
    Key,
    Joystick,
}

/// <summary>
/// Ligacao do push-to-talk: uma tecla (com modificadores opcionais) ou um botao de joystick/volante.
/// Serializacao: "key|VK|Nome|CSAW" ou "joy|indice|botao(0-based)|Nome do volante".
/// </summary>
public sealed record PttBinding
{
    public PttKind Kind { get; init; } = PttKind.None;
    public int VirtualKey { get; init; }
    public string KeyName { get; init; } = "";
    public bool Ctrl { get; init; }
    public bool Shift { get; init; }
    public bool Alt { get; init; }
    public bool Win { get; init; }
    public string JoystickName { get; init; } = "";
    public int JoystickIndex { get; init; }
    public int Button { get; init; }

    public static PttBinding None { get; } = new();

    /// <summary>Padrao historico do app: Ctrl+Shift+E (73 = E).</summary>
    public static PttBinding Default { get; } = Key(0x45, "E", ctrl: true, shift: true);

    public static PttBinding Key(int virtualKey, string keyName, bool ctrl = false, bool shift = false, bool alt = false, bool win = false) => new()
    {
        Kind = PttKind.Key,
        VirtualKey = virtualKey,
        KeyName = string.IsNullOrWhiteSpace(keyName) ? $"VK{virtualKey:X2}" : keyName.Trim(),
        Ctrl = ctrl,
        Shift = shift,
        Alt = alt,
        Win = win,
    };

    public static PttBinding Joystick(string joystickName, int joystickIndex, int button) => new()
    {
        Kind = PttKind.Joystick,
        JoystickName = (joystickName ?? "").Trim(),
        JoystickIndex = joystickIndex,
        Button = Math.Max(0, button),
    };

    public string Serialize()
    {
        switch (Kind)
        {
            case PttKind.Key:
            {
                var mods = new StringBuilder(4);
                if (Ctrl) mods.Append('C');
                if (Shift) mods.Append('S');
                if (Alt) mods.Append('A');
                if (Win) mods.Append('W');
                return $"key|{VirtualKey}|{Clean(KeyName)}|{mods}";
            }
            case PttKind.Joystick:
                return $"joy|{JoystickIndex}|{Button}|{Clean(JoystickName)}";
            default:
                return "";
        }
    }

    public static PttBinding Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return None;
        var parts = text.Split('|');
        if (parts.Length < 4) return None;

        switch (parts[0])
        {
            case "key":
                if (!int.TryParse(parts[1], out var vk)) return None;
                var mods = parts[3];
                return Key(vk, parts[2], mods.Contains('C'), mods.Contains('S'), mods.Contains('A'), mods.Contains('W'));
            case "joy":
                if (!int.TryParse(parts[1], out var index) || !int.TryParse(parts[2], out var button)) return None;
                return Joystick(parts[3], index, button);
            default:
                return None;
        }
    }

    /// <summary>Texto para o painel: "Ctrl+Shift+E", "Botão 5 — Logitech G29" ou "não definido".</summary>
    public string Display
    {
        get
        {
            switch (Kind)
            {
                case PttKind.Key:
                {
                    var parts = new List<string>(5);
                    if (Ctrl) parts.Add("Ctrl");
                    if (Shift) parts.Add("Shift");
                    if (Alt) parts.Add("Alt");
                    if (Win) parts.Add("Win");
                    parts.Add(KeyName);
                    return string.Join("+", parts);
                }
                case PttKind.Joystick:
                {
                    var name = string.IsNullOrWhiteSpace(JoystickName) ? $"joystick {JoystickIndex}" : JoystickName;
                    return $"Botão {Button + 1} — {name}";
                }
                default:
                    return "não definido";
            }
        }
    }

    /// <summary>Casa com o evento de teclado (tecla + estado dos modificadores exatamente igual).</summary>
    public bool MatchesKey(int virtualKey, bool ctrl, bool shift, bool alt, bool win) =>
        Kind == PttKind.Key
        && virtualKey == VirtualKey
        && ctrl == Ctrl
        && shift == Shift
        && alt == Alt
        && win == Win;

    private static string Clean(string text) => (text ?? "").Replace("|", " ").Trim();
}
