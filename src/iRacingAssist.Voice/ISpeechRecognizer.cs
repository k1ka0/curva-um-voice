namespace iRacingAssist.Voice;

public interface ISpeechRecognizer : IDisposable
{
    bool IsAvailable { get; }
    bool IsListening { get; }
    string StatusMessage { get; }
    event Action<string>? Recognized;
    event Action<string>? Failed;
    void Start();
    void Stop();
}
