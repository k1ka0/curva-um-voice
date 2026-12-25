using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Telemetry;

/// <summary>Le a fonte numa thread propria e publica as leituras. Nao bloqueia a interface.</summary>
public sealed class TelemetryPoller : IDisposable
{
    private readonly ITelemetrySource _source;
    private readonly int _intervalMs;
    private CancellationTokenSource? _cts;
    private Thread? _thread;

    public TelemetryPoller(ITelemetrySource source, int intervalMs = 100)
    {
        _source = source;
        _intervalMs = Math.Max(10, intervalMs);
        Latest = new TelemetrySnapshot { Mode = source.Mode };
    }

    public TelemetrySnapshot Latest { get; private set; }
    public event Action<TelemetrySnapshot>? Updated;
    public event Action<Exception>? Failed;

    public void Start()
    {
        if (_thread is not null) return;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _thread = new Thread(() => Loop(token))
        {
            IsBackground = true,
            Name = "iRacingAssist.Telemetry",
            Priority = ThreadPriority.BelowNormal,
        };
        _thread.Start();
    }

    public void Stop()
    {
        _cts?.Cancel();
        _thread?.Join(1000);
        _thread = null;
        _cts?.Dispose();
        _cts = null;
    }

    private void Loop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                Latest = _source.Read();
                Updated?.Invoke(Latest);
            }
            catch (Exception ex)
            {
                Failed?.Invoke(ex);
            }

            if (token.WaitHandle.WaitOne(_intervalMs)) break;
        }
    }

    public void Dispose() => Stop();
}
