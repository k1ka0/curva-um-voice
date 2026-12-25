using System.Text.Json;
using iRacingAssist.Core.Telemetry;

namespace iRacingAssist.Core.Strategy;

/// <summary>
/// Memoria de consumo por carro + pista, guardada em JSON entre sessoes.
/// Permite calcular abastecimento ja na volta 1 (media aparada das ultimas 20 voltas limpas).
/// </summary>
public sealed class FuelMemoryStore
{
    public const int MaxSamples = 20;
    public const double MinSample = 0.2;
    public const double MaxSample = 25.0;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    private readonly object _sync = new();
    private readonly string _path;
    private readonly Dictionary<string, Entry> _data = new(StringComparer.Ordinal);

    public FuelMemoryStore(string? path = null)
    {
        _path = path ?? DefaultPath;
        Load();
    }

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iRacingAssistAI", "memoria_combustivel.json");

    /// <summary>Chave carro@pista, normalizada. Vazia quando a telemetria ainda nao sabe o carro ou a pista.</summary>
    public static string KeyFor(string? carName, string? trackName)
    {
        var car = (carName ?? "").Trim().ToLowerInvariant();
        var track = (trackName ?? "").Trim().ToLowerInvariant();
        return car.Length == 0 || track.Length == 0 ? "" : $"{car}@{track}";
    }

    public static string KeyFor(TelemetrySnapshot s) => KeyFor(s.CarName, s.TrackName);

    public void AddSample(string key, double litersPerLap)
    {
        if (string.IsNullOrEmpty(key) || litersPerLap < MinSample || litersPerLap > MaxSample) return;
        lock (_sync)
        {
            if (!_data.TryGetValue(key, out var entry))
            {
                entry = new Entry();
                _data[key] = entry;
            }

            entry.FuelSamples.Add(Math.Round(litersPerLap, 4));
            if (entry.FuelSamples.Count > MaxSamples)
            {
                entry.FuelSamples.RemoveRange(0, entry.FuelSamples.Count - MaxSamples);
            }
        }
    }

    public int Count(string? key)
    {
        if (string.IsNullOrEmpty(key)) return 0;
        lock (_sync)
        {
            return _data.TryGetValue(key, out var entry) ? entry.FuelSamples.Count : 0;
        }
    }

    /// <summary>Media aparada: com 6+ amostras descarta 10% de cada ponta. Null com menos de 2 amostras.</summary>
    public double? AveragePerLap(string? key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        List<double> samples;
        lock (_sync)
        {
            if (!_data.TryGetValue(key, out var entry) || entry.FuelSamples.Count < 2) return null;
            samples = entry.FuelSamples.ToList();
        }

        var ordered = samples.OrderBy(x => x).ToList();
        if (ordered.Count >= 6)
        {
            var cut = Math.Max(1, ordered.Count / 10);
            ordered = ordered.Skip(cut).Take(ordered.Count - cut * 2).ToList();
        }

        return ordered.Count == 0 ? null : ordered.Average();
    }

    public void Save()
    {
        try
        {
            string json;
            lock (_sync)
            {
                json = JsonSerializer.Serialize(_data, Options);
            }

            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception)
        {
            // memoria e conveniencia: falha de disco nao pode derrubar a corrida
        }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var parsed = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(_path), Options);
            if (parsed is null) return;
            lock (_sync)
            {
                foreach (var (key, entry) in parsed)
                {
                    if (entry?.FuelSamples is null) continue;
                    entry.FuelSamples = entry.FuelSamples.Where(x => x >= MinSample && x <= MaxSample).TakeLast(MaxSamples).ToList();
                    _data[key] = entry;
                }
            }
        }
        catch (Exception)
        {
            // arquivo ilegivel: comeca vazio
        }
    }

    public sealed class Entry
    {
        public List<double> FuelSamples { get; set; } = new();
    }
}
