using iRacingAssist.Core.Config;

namespace iRacingAssist.Tests;

public class AppPathsTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), $"curvaum-{Guid.NewGuid():N}");

    public void Dispose()
    {
        try { Directory.Delete(_temp, true); } catch (IOException) { }
    }

    [Fact]
    public void PastaNova_TemONomeDoProduto()
    {
        Assert.Equal("Curva Um Voice", AppPaths.ProductName);
        Assert.EndsWith(Path.Combine("Local", "CurvaUmVoice", "configuracoes.json"), AppPaths.ConfigFile);
        Assert.EndsWith("history.db", AppPaths.HistoryFile);
        Assert.EndsWith("models", AppPaths.ModelsDirectory);
    }

    [Fact]
    public void MigraDadosDaPastaAntigaSemApagar()
    {
        var from = Path.Combine(_temp, "iRacingAssistAI");
        var to = Path.Combine(_temp, "CurvaUmVoice");
        Directory.CreateDirectory(Path.Combine(from, "models"));
        Directory.CreateDirectory(Path.Combine(from, "relatorios"));
        File.WriteAllText(Path.Combine(from, "configuracoes.json"), "{}");
        File.WriteAllText(Path.Combine(from, "memoria_combustivel.json"), "{}");
        File.WriteAllText(Path.Combine(from, "history.db"), "db");
        File.WriteAllText(Path.Combine(from, "models", "ggml-small-q5_1.bin"), "modelo");
        File.WriteAllText(Path.Combine(from, "relatorios", "relatorio-1.md"), "rel");

        Assert.True(AppPaths.Migrate(from, to));

        Assert.Equal("{}", File.ReadAllText(Path.Combine(to, "configuracoes.json")));
        Assert.Equal("db", File.ReadAllText(Path.Combine(to, "history.db")));
        Assert.Equal("modelo", File.ReadAllText(Path.Combine(to, "models", "ggml-small-q5_1.bin")));
        Assert.Equal("rel", File.ReadAllText(Path.Combine(to, "relatorios", "relatorio-1.md")));
        Assert.True(File.Exists(Path.Combine(from, "configuracoes.json")), "o original continua na pasta antiga");
    }

    [Fact]
    public void NaoMigraDeNovoQuandoJaTemDados()
    {
        var from = Path.Combine(_temp, "iRacingAssistAI");
        var to = Path.Combine(_temp, "CurvaUmVoice");
        Directory.CreateDirectory(from);
        Directory.CreateDirectory(to);
        File.WriteAllText(Path.Combine(from, "configuracoes.json"), "{\"antigo\":true}");
        File.WriteAllText(Path.Combine(to, "configuracoes.json"), "{\"novo\":true}");

        Assert.False(AppPaths.Migrate(from, to));
        Assert.Equal("{\"novo\":true}", File.ReadAllText(Path.Combine(to, "configuracoes.json")));
    }

    [Fact]
    public void SemPastaAntiga_NaoFazNada()
    {
        Assert.False(AppPaths.Migrate(Path.Combine(_temp, "nao-existe"), Path.Combine(_temp, "novo")));
        Assert.False(Directory.Exists(Path.Combine(_temp, "novo")));
    }
}
