namespace iRacingAssist.Core.Config;

/// <summary>
/// Pastas e arquivos do produto (nome proprio: Curva Um Voice). Os dados ficam em
/// %LOCALAPPDATA%\CurvaUmVoice; na primeira execucao o que existia no diretorio antigo
/// (iRacingAssistAI) e copiado para ca sem apagar o original.
/// </summary>
public static class AppPaths
{
    public const string ProductName = "Curva Um Voice";
    public const string FolderName = "CurvaUmVoice";
    public const string LegacyFolderName = "iRacingAssistAI";

    public static string LocalRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FolderName);

    public static string LegacyRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LegacyFolderName);

    public static string ConfigFile => Path.Combine(LocalRoot, "configuracoes.json");
    public static string LogsDirectory => Path.Combine(LocalRoot, "logs");
    public static string ModelsDirectory => Path.Combine(LocalRoot, "models");
    public static string ReportsDirectory => Path.Combine(LocalRoot, "relatorios");
    public static string HistoryFile => Path.Combine(LocalRoot, "history.db");
    public static string FuelMemoryFile => Path.Combine(LocalRoot, "memoria_combustivel.json");

    /// <summary>Primeira execucao com o nome novo: copia config, memoria, historico, modelo e relatorios.</summary>
    public static bool MigrateLegacyIfNeeded() => Migrate(LegacyRoot, LocalRoot);

    /// <summary>Copia os dados de uma pasta antiga para a nova quando a nova ainda esta vazia (sem apagar a antiga).</summary>
    public static bool Migrate(string fromRoot, string toRoot)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(fromRoot) || string.IsNullOrWhiteSpace(toRoot)) return false;
            if (!Directory.Exists(fromRoot) || string.Equals(fromRoot, toRoot, StringComparison.OrdinalIgnoreCase)) return false;
            if (Directory.Exists(toRoot) && Directory.GetFiles(toRoot).Length > 0) return false;

            Directory.CreateDirectory(toRoot);
            foreach (var name in new[] { "configuracoes.json", "memoria_combustivel.json", "history.db", "history.db-wal", "history.db-shm" })
            {
                CopyFile(Path.Combine(fromRoot, name), Path.Combine(toRoot, name));
            }

            CopyDirectory(Path.Combine(fromRoot, "models"), Path.Combine(toRoot, "models"));
            CopyDirectory(Path.Combine(fromRoot, "relatorios"), Path.Combine(toRoot, "relatorios"));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void CopyFile(string from, string to)
    {
        if (!File.Exists(from) || File.Exists(to)) return;
        File.Copy(from, to);
    }

    private static void CopyDirectory(string from, string to)
    {
        if (!Directory.Exists(from)) return;
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from))
        {
            CopyFile(file, Path.Combine(to, Path.GetFileName(file)));
        }

        foreach (var directory in Directory.GetDirectories(from))
        {
            CopyDirectory(directory, Path.Combine(to, Path.GetFileName(directory)));
        }
    }
}
