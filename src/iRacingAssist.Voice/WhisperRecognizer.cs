using System.Text;
using NAudio.Wave;
using Whisper.net;

namespace iRacingAssist.Voice;

/// <summary>
/// Reconhecimento local com Whisper (whisper.cpp via Whisper.net) e captura propria pelo NAudio,
/// o que permite escolher o microfone (o SpeechRecognizer do Windows so usa o padrao).
/// Fluxo: grava 16 kHz mono -> VAD corta a frase -> Whisper transcreve em pt-BR -> evento Recognized.
/// </summary>
public sealed class WhisperRecognizer : ISpeechRecognizer
{
    public const int SampleRate = 16000;
    public const string DefaultModelFileName = "ggml-small-q5_1.bin";

    /// <summary>Vocabulario do radio: enviesa o Whisper para os comandos de corrida em pt-BR.</summary>
    public const string CommandPrompt =
        "Comandos de corrida em português do Brasil. " +
        "Quanto combustível tenho? Quantas voltas consigo fazer? Consigo terminar a corrida? Qual minha posição? " +
        "Qual minha melhor volta? Qual circuito é esse? O que está marcado no box? " +
        "Coloca trinta litros no box. Abastece até o fim. Tanque cheio. Tira o abastecimento. " +
        "Troca os pneus. Troca só os pneus dianteiros. Troca o traseiro esquerdo. Não troca os pneus. " +
        "Pneu de chuva. Pneu seco. Ativa o reparo rápido. Limpa o para-brisa. Limpa tudo. " +
        "Avisa que vou entrar no pit. Vou sair do box. Passa pela esquerda. Passa pela direita. Obrigado. Desculpa. Boa sorte.";

    private WhisperFactory _factory;
    private WhisperProcessor _processor;
    private readonly object _whisperLock = new();
    private readonly VadSegmenter _vad = new(SampleRate, 0.012, 0.008, 650, 250, 15000);

    private WaveIn? _waveIn;
    private int _deviceNumber;
    private int _pendingTranscriptions;
    private StringBuilder? _segmentBuffer;

    private WhisperRecognizer(WhisperFactory factory, WhisperProcessor processor, int deviceNumber, string modelPath)
    {
        _factory = factory;
        _processor = processor;
        _deviceNumber = deviceNumber;
        ModelPath = modelPath;
        IsAvailable = true;
        StatusMessage = "Reconhecimento pronto (Whisper local, pt-BR)";
    }

    public string ModelPath { get; private set; }

    private void AttachProcessor(WhisperProcessor processor) => _processor = processor;
    public bool IsAvailable { get; }
    public bool IsListening { get; private set; }
    public string StatusMessage { get; private set; }

    public event Action<string>? Recognized;
    public event Action<string>? Failed;
    public event Action<string>? Diagnostic;

    public static string DefaultModelsDirectory => iRacingAssist.Core.Config.AppPaths.ModelsDirectory;

    public static string DefaultModelPath => Path.Combine(DefaultModelsDirectory, DefaultModelFileName);

    public static bool TryCreate(string? modelPath, int deviceNumber, out WhisperRecognizer? recognizer, out string error)
    {
        recognizer = null;
        error = "";
        var path = string.IsNullOrWhiteSpace(modelPath) ? DefaultModelPath : modelPath;
        try
        {
            if (!File.Exists(path))
            {
                error = $"modelo Whisper não encontrado em {path}";
                return false;
            }

            var factory = WhisperFactory.FromPath(path);
            var created = new WhisperRecognizer(factory, null!, deviceNumber, path);
            var processor = factory.CreateBuilder()
                .WithLanguage("pt")
                .WithPrompt(CommandPrompt)
                .WithNoContext()
                .WithThreads(Math.Max(2, Math.Min(8, Environment.ProcessorCount - 1)))
                .WithSegmentEventHandler(segment => created._segmentBuffer?.Append(segment.Text))
                .Build();
            created.AttachProcessor(processor);
            recognizer = created;
            return true;
        }
        catch (Exception ex)
        {
            error = $"falha ao carregar o Whisper: {ex.Message}";
            return false;
        }
    }

    /// <summary>Troca o arquivo do modelo em runtime (tela de Configuracao). Devolve false e mantem o atual se falhar.</summary>
    public bool SwitchModel(string modelPath, out string error)
    {
        error = "";
        try
        {
            if (!File.Exists(modelPath))
            {
                error = $"modelo não encontrado em {modelPath}";
                return false;
            }

            if (string.Equals(Path.GetFullPath(modelPath), Path.GetFullPath(ModelPath), StringComparison.OrdinalIgnoreCase)) return true;
            if (IsListening) Stop();

            var factory = WhisperFactory.FromPath(modelPath);
            var processor = factory.CreateBuilder()
                .WithLanguage("pt")
                .WithPrompt(CommandPrompt)
                .WithNoContext()
                .WithThreads(Math.Max(2, Math.Min(8, Environment.ProcessorCount - 1)))
                .WithSegmentEventHandler(segment => _segmentBuffer?.Append(segment.Text))
                .Build();

            WhisperFactory oldFactory;
            WhisperProcessor oldProcessor;
            lock (_whisperLock)
            {
                oldFactory = _factory;
                oldProcessor = _processor;
                _factory = factory;
                _processor = processor;
                ModelPath = modelPath;
            }

            try
            {
                oldProcessor.Dispose();
                oldFactory.Dispose();
            }
            catch (Exception)
            {
            }

            Diagnostic?.Invoke($"modelo Whisper trocado para {Path.GetFileName(modelPath)}");
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public void SetInputDevice(int deviceNumber)
    {
        if (IsListening) Stop();
        _deviceNumber = deviceNumber;
    }

    public void Start()
    {
        if (IsListening) return;
        try
        {
            _vad.Reset();
            var waveIn = new WaveIn
            {
                WaveFormat = new WaveFormat(SampleRate, 16, 1),
                DeviceNumber = _deviceNumber,
                BufferMilliseconds = 60,
                NumberOfBuffers = 4,
            };
            waveIn.DataAvailable += OnDataAvailable;
            waveIn.RecordingStopped += OnRecordingStopped;
            _waveIn = waveIn;
            waveIn.StartRecording();
            IsListening = true;
            StatusMessage = "Ouvindo...";
            Diagnostic?.Invoke($"gravando do dispositivo {(_deviceNumber < 0 ? "padrão do Windows" : _deviceNumber.ToString())} (Whisper)");
        }
        catch (Exception ex)
        {
            StatusMessage = $"Falha ao abrir o microfone selecionado: {ex.Message}";
            Failed?.Invoke(StatusMessage);
            DisposeWaveIn();
        }
    }

    public void Stop()
    {
        DisposeWaveIn();
        IsListening = false;
        StatusMessage = "Reconhecimento pronto (Whisper local, pt-BR)";

        // hold-to-talk: solta o botao antes do silencio final do VAD -> transcreve o que foi gravado
        if (_vad.Flush() is { } pending)
        {
            QueueTranscription(pending);
        }
    }

    private void DisposeWaveIn()
    {
        var waveIn = _waveIn;
        _waveIn = null;
        if (waveIn is null) return;
        try
        {
            waveIn.DataAvailable -= OnDataAvailable;
            waveIn.RecordingStopped -= OnRecordingStopped;
            waveIn.StopRecording();
        }
        catch (Exception)
        {
        }
        finally
        {
            try
            {
                waveIn.Dispose();
            }
            catch (Exception)
            {
            }
        }
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0) return;
        var samples = new float[e.BytesRecorded / 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = BitConverter.ToInt16(e.Buffer, i * 2) / 32768f;
        }

        foreach (var segment in _vad.Feed(samples))
        {
            QueueTranscription(segment);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is null || !IsListening) return;
        StatusMessage = $"Microfone interrompido: {e.Exception.Message}";
        Diagnostic?.Invoke(StatusMessage);
        Failed?.Invoke(StatusMessage);
    }

    private void QueueTranscription(float[] samples)
    {
        Interlocked.Increment(ref _pendingTranscriptions);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                Transcribe(samples);
            }
            finally
            {
                Interlocked.Decrement(ref _pendingTranscriptions);
            }
        });
    }

    /// <summary>Transcreve um trecho qualquer (16 kHz mono) — usado pelos testes e por ferramentas.</summary>
    public string TranscribeText(float[] samples) => TranscribeCore(samples);

    private string TranscribeCore(float[] samples)
    {
        lock (_whisperLock)
        {
            _segmentBuffer = new StringBuilder();
            try
            {
                _processor.Process(samples);
                return CleanText(_segmentBuffer.ToString());
            }
            finally
            {
                _segmentBuffer = null;
            }
        }
    }

    private void Transcribe(float[] samples)
    {
        var started = DateTime.UtcNow;
        try
        {
            var text = TranscribeCore(samples);

            var ms = (int)(DateTime.UtcNow - started).TotalMilliseconds;
            Diagnostic?.Invoke($"whisper: {ms} ms para {samples.Length * 1000 / SampleRate} ms de audio -> \"{text}\"");

            if (text.Length == 0) return;
            Recognized?.Invoke(text);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Falha ao transcrever: {ex.Message}";
            Diagnostic?.Invoke($"whisper falhou: {ex.Message}");
            Failed?.Invoke(StatusMessage);
        }
    }

    /// <summary>Whisper devolve pontuacao; o interpretador normaliza de novo, mas tira espacos duplos aqui.</summary>
    private static string CleanText(string text)
    {
        var cleaned = text.Replace("[", "").Replace("]", " ").Trim();
        while (cleaned.Contains("  ", StringComparison.Ordinal)) cleaned = cleaned.Replace("  ", " ", StringComparison.Ordinal);
        return cleaned;
    }

    public void Dispose()
    {
        DisposeWaveIn();
        try
        {
            lock (_whisperLock)
            {
                _processor.Dispose();
            }

            _factory.Dispose();
        }
        catch (Exception)
        {
        }
    }
}
