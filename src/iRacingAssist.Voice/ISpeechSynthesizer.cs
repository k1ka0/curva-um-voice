namespace iRacingAssist.Voice;

public interface ISpeechSynthesizer : IDisposable
{
    bool IsAvailable { get; }
    string ActiveVoiceName { get; }
    string StatusMessage { get; }
    IReadOnlyList<string> PtBrVoices { get; }
    int Volume { get; set; }
    int Rate { get; set; }
    bool TrySelectVoice(string name);
    void Speak(string text);
    void Stop();
}
