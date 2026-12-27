using System.Text.Json;

namespace iRacingAssist.Core.Config;

public sealed class AppConfig
{
    public double MarginLaps { get; set; } = 0.5;

    /// <summary>Custo estimado de uma parada no box em segundos (usado no plano de corrida).</summary>
    public double PitLossSeconds { get; set; } = 30;

    /// <summary>Oferecer o plano de corrida por voz quando a corrida comeca (uma vez por sessao).</summary>
    public bool PlanOfferEnabled { get; set; } = true;

    /// <summary>Ao aceitar o plano, marcar automaticamente o combustivel da proxima parada no box (e re-marcar apos cada parada).</summary>
    public bool PlanAutoApply { get; set; }

    /// <summary>Marcar tambem a troca dos 4 pneus em cada parada quando o plano e aplicado automaticamente.</summary>
    public bool PlanAutoApplyTires { get; set; }

    /// <summary>Spotter por voz (carro ao lado e perigo a frente), estilo Crew Chief.</summary>
    public bool SpotterEnabled { get; set; } = true;

    /// <summary>No modo "silencio", avisos criticos de seguranca continuam sendo falados.</summary>
    public bool CriticalAlertsInSilence { get; set; } = true;

    /// <summary>Coach automatico no treino/teste (erros repetidos nas duas ultimas voltas).</summary>
    public bool CoachAutoEnabled { get; set; } = true;

    /// <summary>Legenda flutuante sobre o jogo (overlay) ligada — lembrada entre execucoes.</summary>
    public bool OverlayVisible { get; set; }

    /// <summary>Posicao da legenda: BottomCenter (padrao), BottomLeft, BottomRight, TopCenter, TopLeft, TopRight, MiddleLeft, MiddleRight ou Custom.</summary>
    public string OverlayPosition { get; set; } = "BottomCenter";

    /// <summary>Indice do monitor onde a legenda aparece (0 = principal; ordem de OverlayLayout/Monitors).</summary>
    public int OverlayScreen { get; set; }

    /// <summary>Coordenadas (DIPs) da posicao Personalizada (arrastada com o mouse).</summary>
    public double OverlayX { get; set; }

    public double OverlayY { get; set; }

    /// <summary>Campos ligados na legenda (lista separada por virgula; ver OverlayFieldSet).</summary>
    public string OverlayFields { get; set; } = OverlayFieldSet.Default;

    /// <summary>Motor de sintese de voz: "sapi" (voz do Windows) ou "piper" (voz neural local via sherpa-onnx).</summary>
    public string TtsEngine { get; set; } = "sapi";

    /// <summary>Voz Piper selecionada (id: faber, cadu, jeff, edresson) — usada quando TtsEngine = "piper".</summary>
    public string PiperVoice { get; set; } = "faber";

    public int SpeechVolume { get; set; } = 80;
    public int SpeechRate { get; set; } = 0;
    public string VoiceName { get; set; } = "";
    public string ActiveListenKey { get; set; } = "Ctrl+Shift+E";

    /// <summary>Push-to-talk: "key|VK|Nome|mods" ou "joy|indice|botao|nome". Vazio = so o botao Ouvir.</summary>
    public string PttBinding { get; set; } = "";
    public bool RadioEffect { get; set; } = true;
    public bool RadioBeeps { get; set; } = true;

    /// <summary>Nome do dispositivo de entrada ("" = padrao do Windows).</summary>
    public string InputDevice { get; set; } = "";

    /// <summary>Nome do dispositivo de saida da voz ("" = padrao do Windows).</summary>
    public string OutputDevice { get; set; } = "";

    /// <summary>IA local opcional (Ollama ou API estilo OpenAI) para interpretar frases fora do vocabulario.</summary>
    public bool LlmEnabled { get; set; }

    /// <summary>"openai" (POST {LlmEndpoint}/chat/completions) ou "ollama" (POST {LlmEndpoint}/api/chat).</summary>
    public string LlmProvider { get; set; } = "openai";

    /// <summary>Ex.: http://localhost:8081/v1 (llama-server) ou http://localhost:11434 (Ollama).</summary>
    public string LlmEndpoint { get; set; } = "http://localhost:8081/v1";

    /// <summary>Vazio = usa o primeiro modelo que o servidor anunciar.</summary>
    public string LlmModel { get; set; } = "";

    /// <summary>Chave de API para provedores externos (vai como Authorization: Bearer). Vazio = sem chave (local/LAN).</summary>
    public string LlmApiKey { get; set; } = "";

    public int LlmTimeoutMs { get; set; } = 4000;

    /// <summary>Grava voltas e perfis no SQLite (%LOCALAPPDATA%\iRacingAssistAI\history.db).</summary>
    public bool HistoryEnabled { get; set; } = true;

    /// <summary>Arquivo do modelo Whisper dentro de %LOCALAPPDATA%\iRacingAssistAI\models ("" = padrao).</summary>
    public string WhisperModel { get; set; } = "";
    public bool StartInDemo { get; set; }
    public int ListenSeconds { get; set; } = 12;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public static string DefaultPath =>
        AppPaths.ConfigFile;

    public static AppConfig Load(string? path = null)
    {
        var file = path ?? DefaultPath;
        try
        {
            if (File.Exists(file))
            {
                var parsed = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(file), Options);
                if (parsed is not null) return parsed;
            }
        }
        catch (Exception)
        {
            // Configuracao invalida cai nos padroes; o chamador registra no log.
        }

        return new AppConfig();
    }

    public void Save(string? path = null)
    {
        var file = path ?? DefaultPath;
        var dir = Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(file, JsonSerializer.Serialize(this, Options));
    }
}
