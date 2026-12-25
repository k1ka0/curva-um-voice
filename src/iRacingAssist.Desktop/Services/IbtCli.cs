using System.IO;
using iRacingAssist.History;
using iRacingAssist.Telemetry;

namespace iRacingAssist.Desktop.Services;

/// <summary>
/// Modo de linha de comando: --import-ibt=caminho. Le o arquivo, grava as voltas no historico,
/// salva o relatorio em markdown e imprime o resumo (stdout redirecionavel).
/// </summary>
public static class IbtCli
{
    public static int Run(string path, bool saveToHistory = true)
    {
        try
        {
            var result = IbtImporter.Import(path);
            Console.WriteLine($"Arquivo .ibt: {Path.GetFileName(path)}");
            Console.WriteLine($"Pista: {(string.IsNullOrWhiteSpace(result.TrackName) ? "(desconhecida)" : result.TrackName)} | Carro: {(string.IsNullOrWhiteSpace(result.CarName) ? "(desconhecido)" : result.CarName)}");
            Console.WriteLine($"Voltas: {result.Laps} (válidas: {result.ValidLaps})");
            Console.WriteLine($"Resumo: {result.Summary}");

            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iRacingAssistAI", "relatorios");
            Directory.CreateDirectory(directory);
            var reportFile = Path.Combine(directory, $"ibt-{Path.GetFileNameWithoutExtension(path)}-{DateTime.Now:yyyyMMdd-HHmmss}.md");
            File.WriteAllText(reportFile, result.Markdown);
            Console.WriteLine($"Relatório: {reportFile}");

            if (saveToHistory && result.Laps > 0)
            {
                using var store = new LapHistoryStore();
                var session = store.StartSession(DateTimeOffset.Now, result.TrackName, result.CarName, "ImportadoIbt", "Ibt");
                foreach (var lap in result.LapRecords)
                {
                    store.SaveLap(session, lap);
                }

                store.EndSession(session, DateTimeOffset.Now, result.Laps, result.BestLapSec);
                Console.WriteLine($"Histórico: {result.Laps} voltas gravadas em {store.DatabasePath}");
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Falha ao importar {path}: {ex.Message}");
            return 2;
        }
    }
}
