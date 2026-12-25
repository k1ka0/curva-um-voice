namespace iRacingAssist.Voice;

public interface ISpeechSynthesizer : IDisposable
{
    bool IsAvailable { get; }

    /// <summary>Alguma fala esta sendo tocada agora.</summary>
    bool IsSpeaking { get; }
    string ActiveVoiceName { get; }
    string StatusMessage { get; }
    IReadOnlyList<string> PtBrVoices { get; }
    int Volume { get; set; }
    int Rate { get; set; }

    /// <summary>Passa a fala pelo filtro de radio de equipe (pit wall).</summary>
    bool RadioEffectEnabled { get; set; }

    /// <summary>Bip de abertura/fechamento do radio antes e depois da fala.</summary>
    bool BeepsEnabled { get; set; }

    /// <summary>Dispositivo de saida do NAudio (-1 = padrao do Windows).</summary>
    int OutputDeviceNumber { get; set; }

    bool TrySelectVoice(string name);
    void Speak(string text);
    void Stop();
}
