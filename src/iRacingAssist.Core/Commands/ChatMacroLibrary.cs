using System.Text;

namespace iRacingAssist.Core.Commands;

/// <summary>
/// Le os atalhos de chat do iRacing (Documents\iRacing\app.ini, secao [Autochat Messages],
/// AutoChatStr1..15) e resolve em qual slot cada frase padrao esta configurada.
/// </summary>
public sealed class ChatMacroLibrary
{
    private readonly Dictionary<int, string> _slots;

    private ChatMacroLibrary(Dictionary<int, string> slots)
    {
        _slots = slots;
    }

    public IReadOnlyDictionary<int, string> Slots => _slots;
    public int Count => _slots.Count;

    public static string DefaultAppIniPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "iRacing", "app.ini");

    public static ChatMacroLibrary Load(string? appIniPath = null)
    {
        try
        {
            var path = appIniPath ?? DefaultAppIniPath;
            if (!File.Exists(path)) return new ChatMacroLibrary(new Dictionary<int, string>());
            // app.ini e ASCII/cp1252; Latin1 preserva os bytes sem precisar de CodePagesEncodingProvider
            var text = Encoding.Latin1.GetString(File.ReadAllBytes(path));
            return FromIni(text);
        }
        catch (Exception)
        {
            return new ChatMacroLibrary(new Dictionary<int, string>());
        }
    }

    public static ChatMacroLibrary FromIni(string content)
    {
        var slots = new Dictionary<int, string>();
        var inSection = false;
        foreach (var raw in content.Split((char)10))
        {
            var line = raw.Trim().TrimStart('\uFEFF');
            if (line.Length == 0 || line.StartsWith(';')) continue;

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                inSection = line.Equals("[Autochat Messages]", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inSection) continue;

            var comment = line.IndexOf(';');
            if (comment >= 0) line = line[..comment].Trim();

            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (!key.StartsWith("AutoChatStr", StringComparison.OrdinalIgnoreCase)) continue;
            if (!int.TryParse(key["AutoChatStr".Length..], out var slot) || slot < 1 || slot > 15) continue;
            if (value.EndsWith('$')) value = value[..^1].Trim();
            if (value.Length > 0) slots[slot] = value;
        }

        return new ChatMacroLibrary(slots);
    }

    /// <summary>Slot (1..15) cuja frase contem o trecho, em ordem de preferencia; zero-based para o broadcast.</summary>
    public int? FindMacro(ChatMacroKind kind)
    {
        var needles = Needles(kind);
        if (needles.Length == 0) return null;

        foreach (var needle in needles)
        {
            foreach (var (slot, text) in _slots.OrderBy(x => x.Key))
            {
                if (text.Contains(needle, StringComparison.OrdinalIgnoreCase)) return slot;
            }
        }

        return null;
    }

    public string? TextOf(int slot) => _slots.TryGetValue(slot, out var text) ? text : null;

    private static string[] Needles(ChatMacroKind kind) => kind switch
    {
        ChatMacroKind.PittingIn => new[] { "pitting in" },
        ChatMacroKind.PittingOut => new[] { "pitting out" },
        ChatMacroKind.PassLeft => new[] { "pass left" },
        ChatMacroKind.PassRight => new[] { "pass right" },
        ChatMacroKind.Sorry => new[] { "sorry" },
        ChatMacroKind.Thanks => new[] { "thanks" },
        ChatMacroKind.YoureWelcome => new[] { "welcome" },
        ChatMacroKind.Ok => new[] { "ok" },
        ChatMacroKind.GoodLuck => new[] { "good luck" },
        ChatMacroKind.GoodRace => new[] { "good race" },
        _ => Array.Empty<string>(),
    };
}
