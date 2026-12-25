using System.Globalization;
using System.Speech.Recognition;
using System.Speech.Synthesis;

namespace iRacingAssist.Voice;

/// <summary>O que o Windows oferece hoje em pt-BR (vozes SAPI e reconhecedores).</summary>
public sealed record SpeechSupportInfo(
    IReadOnlyList<string> PtBrVoices,
    IReadOnlyList<string> PtBrRecognizers,
    IReadOnlyList<string> AllRecognizers)
{
    public bool HasPtBrVoice => PtBrVoices.Count > 0;
    public bool HasPtBrRecognizer => PtBrRecognizers.Count > 0;
}

public static class SpeechSupport
{
    /// <summary>Reconhecedor certo para esta maquina: WinRT (pacote de Fala pt-BR) e, se nao houver, SAPI desktop.</summary>
    public static ISpeechRecognizer CreateRecognizer() =>
        WinRtRecognizer.IsSupported() ? new WinRtRecognizer() : new WindowsRecognizer();

    public const string MissingRecognizerMessage =
        "Reconhecimento de voz do Windows indisponível: instale o pacote de Fala em português (Brasil) nas configurações de Idioma do Windows. Enquanto isso, use o campo de texto.";

    public static SpeechSupportInfo Probe()
    {
        var voices = new List<string>();
        try
        {
            using var synth = new SpeechSynthesizer();
            foreach (var voice in synth.GetInstalledVoices())
            {
                if (!voice.Enabled) continue;
                if (voice.VoiceInfo.Culture.Name.StartsWith("pt", StringComparison.OrdinalIgnoreCase))
                {
                    voices.Add(voice.VoiceInfo.Name);
                }
            }
        }
        catch (Exception)
        {
            // sem vozes SAPI: a interface mostra indisponivel
        }

        var all = new List<string>();
        var pt = new List<string>();
        try
        {
            foreach (var recognizer in SpeechRecognitionEngine.InstalledRecognizers())
            {
                all.Add($"{recognizer.Name} ({recognizer.Culture.Name})");
                if (recognizer.Culture.Name.StartsWith("pt", StringComparison.OrdinalIgnoreCase))
                {
                    pt.Add(recognizer.Name);
                }
            }
        }
        catch (Exception)
        {
            // sem reconhecedores: idem
        }

        return new SpeechSupportInfo(voices, pt, all);
    }

    public static CultureInfo? FindPtBrCulture()
    {
        try
        {
            foreach (var recognizer in SpeechRecognitionEngine.InstalledRecognizers())
            {
                if (recognizer.Culture.Name.StartsWith("pt", StringComparison.OrdinalIgnoreCase))
                {
                    return recognizer.Culture;
                }
            }
        }
        catch (Exception)
        {
        }

        return null;
    }
}
