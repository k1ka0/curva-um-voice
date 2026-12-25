using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Config;
using iRacingAssist.Telemetry;
using iRacingAssist.Voice;
using Microsoft.Win32;

namespace iRacingAssist.Desktop.Services;

/// <summary>
/// Diagnóstico do ambiente: versões, iRacing, voz, dispositivos, dados, IA local.
/// Usado pelo botão "Diagnóstico" e por "CurvaUmVoice.exe --diagnostico".
/// </summary>
public static class DiagnosticReport
{
    public static string Build(AppHost? host, AppConfig config)
    {
        var text = new StringBuilder();
        var product = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?";
        text.AppendLine("Curva Um Voice — diagnóstico");
        text.AppendLine($"Gerado em: {DateTime.Now:dd/MM/yyyy HH:mm:ss}");
        text.AppendLine($"Produto: {product} · .NET {Environment.Version} · {RuntimeInformation.OSDescription} ({RuntimeInformation.ProcessArchitecture})");
        var appElevated = ElevationGuard.IsCurrentProcessElevated();
        text.AppendLine($"Aplicativo elevado: {(appElevated ? "sim" : "não")}");
        text.AppendLine();

        Section(text, "iRacing", () =>
        {
            var simElevated = ElevationGuard.IsSimElevated();
            text.AppendLine(simElevated is null
                ? "  Processo do iRacing: não está rodando"
                : $"  Processo do iRacing: rodando · elevado: {(simElevated == true ? "sim" : "não")}{(simElevated == true && !appElevated ? "  ⚠ UIPI bloqueia comandos de box/chat" : "")}");
            text.AppendLine(MemoryMapExists() ? "  Memória compartilhada Local\\IRSDKMemMapFileName: presente" : "  Memória compartilhada Local\\IRSDKMemMapFileName: ausente (iRacing não está em pista)");
            var macros = ChatMacroLibraryProbe();
            text.AppendLine(macros is null ? "  app.ini: não encontrado" : $"  app.ini: encontrado · {macros} atalho(s) de chat");
        });

        Section(text, "Voz", () =>
        {
            var synth = host?.Synth;
            if (synth is not null)
            {
                text.AppendLine($"  Síntese: {synth.StatusMessage} · voz {synth.ActiveVoiceName ?? "(padrão)"}");
            }
            else
            {
                using var probe = new WindowsSynthesizer(config.VoiceName, config.SpeechVolume, config.SpeechRate);
                text.AppendLine($"  Síntese: {probe.StatusMessage} · voz {probe.ActiveVoiceName ?? "(padrão)"}");
            }

            var whisperModel = Path.Combine(AppPaths.ModelsDirectory, string.IsNullOrWhiteSpace(config.WhisperModel) ? WhisperRecognizer.DefaultModelFileName : config.WhisperModel);
            text.AppendLine(File.Exists(whisperModel)
                ? $"  Modelo Whisper: {whisperModel} ({new FileInfo(whisperModel).Length / (1024 * 1024)} MB)"
                : $"  Modelo Whisper: AUSENTE em {whisperModel} (reconhecimento cai no Windows/WinRT)");
            text.AppendLine($"  Reconhecimento em uso: {DescribeEngine(host)}");
            text.AppendLine($"  Consentimento de fala do Windows: {SpeechConsent()}");
            var inputs = host?.InputDevices ?? AudioDevices.Capture();
            var outputs = host?.OutputDevices ?? AudioDevices.Playback();
            text.AppendLine($"  Microfone: {(host?.InputDeviceName ?? (string.IsNullOrWhiteSpace(config.InputDevice) ? AudioDevices.DefaultLabel : config.InputDevice))} · dispositivos de captura: {Math.Max(0, inputs.Count - 1)}");
            text.AppendLine($"  Saída de voz: {(host?.OutputDeviceName ?? (string.IsNullOrWhiteSpace(config.OutputDevice) ? AudioDevices.DefaultLabel : config.OutputDevice))} · saídas: {Math.Max(0, outputs.Count - 1)}");
            text.AppendLine($"  Push-to-talk: {(host?.Ptt.Binding.Display ?? ConfigPtt(config))}");
            var joysticks = JoystickInput.List();
            text.AppendLine(joysticks.Count == 0
                ? "  Joysticks/volantes: nenhum detectado"
                : "  Joysticks/volantes: " + string.Join(" | ", joysticks.Select(j => $"[{j.Index}] {j.Name} ({j.Buttons} botões)")));
        });

        Section(text, "Dados e histórico", () =>
        {
            text.AppendLine($"  Configuração: {AppPaths.ConfigFile} · {(File.Exists(AppPaths.ConfigFile) ? "presente" : "ausente")}");
            text.AppendLine($"  Histórico ligado: {(config.HistoryEnabled ? "sim" : "não")}");
            if (File.Exists(AppPaths.HistoryFile))
            {
                var size = new FileInfo(AppPaths.HistoryFile).Length;
                text.AppendLine($"  Banco de histórico: {AppPaths.HistoryFile} ({size / 1024} KB)");
            }
            else
            {
                text.AppendLine($"  Banco de histórico: ausente ({AppPaths.HistoryFile})");
            }

            var reports = Directory.Exists(AppPaths.ReportsDirectory) ? Directory.GetFiles(AppPaths.ReportsDirectory).Length : 0;
            text.AppendLine($"  Relatórios: {AppPaths.ReportsDirectory} · {reports} arquivo(s)");
            text.AppendLine($"  Memória de consumo: {(File.Exists(AppPaths.FuelMemoryFile) ? "presente" : "ausente")}");
            text.AppendLine($"  Logs: {AppPaths.LogsDirectory}");
            text.AppendLine($"  Dados antigos (iRacingAssistAI): {(Directory.Exists(AppPaths.LegacyRoot) ? "presentes" : "nenhum")}");
        });

        Section(text, "Configuração em uso", () =>
        {
            text.AppendLine($"  Margem de segurança: {config.MarginLaps:0.0} volta · janela de escuta: {config.ListenSeconds} s");
            text.AppendLine($"  Rádio: efeito {(config.RadioEffect ? "ligado" : "desligado")} · bips {(config.RadioBeeps ? "ligado" : "desligado")} · volume {config.SpeechVolume} · velocidade {config.SpeechRate}");
            text.AppendLine($"  IA local: {(config.LlmEnabled ? $"ligada · {config.LlmProvider} · {config.LlmEndpoint} · modelo {(string.IsNullOrWhiteSpace(config.LlmModel) ? "(primeiro do servidor)" : config.LlmModel)} · timeout {config.LlmTimeoutMs} ms" : "desligada")}");
            text.AppendLine($"  Fonte de telemetria: {(host is null ? "(modo diagnóstico)" : host.IsDemoMode ? "demonstração" : "iRacing")}");
        });

        return text.ToString();
    }

    public static string Save(string text)
    {
        Directory.CreateDirectory(AppPaths.ReportsDirectory);
        var file = Path.Combine(AppPaths.ReportsDirectory, $"diagnostico-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        File.WriteAllText(file, text);
        return file;
    }

    private static void Section(StringBuilder text, string title, Action body)
    {
        text.AppendLine($"== {title} ==");
        try
        {
            body();
        }
        catch (Exception ex)
        {
            text.AppendLine($"  (falha ao coletar: {ex.Message})");
        }

        text.AppendLine();
    }

    private static string DescribeEngine(AppHost? host)
    {
        if (host is not null)
        {
            return host.RecognizerEngine switch
            {
                "whisper" => "Whisper local (pt-BR)",
                "winrt" => "Windows WinRT (pt-BR, só microfone padrão)",
                _ => "SAPI desktop",
            };
        }

        var support = SpeechSupport.Probe();
        var whisper = File.Exists(Path.Combine(AppPaths.ModelsDirectory, WhisperRecognizer.DefaultModelFileName));
        if (whisper) return "Whisper local (pt-BR)";
        if (WinRtRecognizer.IsSupported()) return "Windows WinRT (pt-BR)";
        return support.HasPtBrRecognizer ? "SAPI desktop" : "nenhum reconhecedor disponível";
    }

    private static string ConfigPtt(AppConfig config)
    {
        var binding = PttBinding.Parse(config.PttBinding);
        return binding.Kind == PttKind.None ? "não definido" : binding.Display;
    }

    private static string SpeechConsent()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy");
            var value = key?.GetValue("HasAccepted");
            return value is null ? "não definido" : (Convert.ToInt32(value) == 1 ? "aceito" : "pendente (Configurações → Privacidade → Fala)");
        }
        catch (Exception)
        {
            return "desconhecido";
        }
    }

    private static string? ChatMacroLibraryProbe()
    {
        try
        {
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var ini = Path.Combine(docs, "iRacing", "app.ini");
            if (!File.Exists(ini)) return null;
            var library = ChatMacroLibrary.FromIni(File.ReadAllText(ini));
            return library.Slots.Count.ToString();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool MemoryMapExists()
    {
        try
        {
            using var map = System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting(@"Local\IRSDKMemMapFileName");
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
