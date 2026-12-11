using System.Text.Json;
using System.Text.Json.Serialization;
using Mach1.Core;

namespace Mach1.Application;

public sealed record AppConfiguration
{
    public const int CurrentSchema = 2;
    public int SchemaVersion { get; init; } = CurrentSchema;
    public List<DisplayProfile> Profiles { get; init; } = Presets.Create([]);
    public Guid? ActiveProfileId { get; init; }
    public bool RotateProfiles { get; init; }
    public int IntervalSeconds { get; init; } = 1;
    public bool StartMinimized { get; init; }
    public bool MinimizeToTray { get; init; } = true;
    public bool CloseToTray { get; init; } = true;
    public bool ClearOnExit { get; init; }
    public bool StartWithWindows { get; init; }
}

public static class ConfigurationValidator
{
    public static void Validate(AppConfiguration config)
    {
        if (config.SchemaVersion != AppConfiguration.CurrentSchema || config.IntervalSeconds is < 1 or > 60 ||
            config.Profiles is null || config.Profiles.Count is < 1 or > 100)
            throw new InvalidDataException("Schéma, intervalo (1–60 s) ou quantidade de perfis inválidos.");
        if (config.Profiles.Any(p => p is null)) throw new InvalidDataException("Perfil nulo não permitido.");
        if (config.Profiles.Select(p => p.Id).Distinct().Count() != config.Profiles.Count)
            throw new InvalidDataException("IDs de perfil duplicados.");
        foreach (var profile in config.Profiles)
        {
            if (profile.Id == Guid.Empty || string.IsNullOrWhiteSpace(profile.Name) || profile.Name.Length > 100 ||
                profile.DurationSeconds is < 1 or > 3600 || !Enum.IsDefined(profile.Unit) ||
                !double.IsFinite(profile.BarMin) || !double.IsFinite(profile.BarMax) || profile.BarMin >= profile.BarMax)
                throw new InvalidDataException("Perfil, duração ou limites da barra inválidos.");
            foreach (var binding in new[] { profile.Bar, profile.Top, profile.Bottom })
                if (binding is null || string.IsNullOrWhiteSpace(binding.SensorId) || binding.SensorId.Length > 512 || !Enum.IsDefined(binding.Kind))
                    throw new InvalidDataException("Vínculo de sensor inválido.");
        }
        if (config.ActiveProfileId is { } id && !config.Profiles.Any(p => p.Id == id))
            throw new InvalidDataException("Perfil ativo inexistente.");
    }
}

public sealed class ConfigurationStore(string directory)
{
    public static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MACH1DisplayController");
    public string FilePath => Path.Combine(directory, "settings.json");
    public string? LastWarning { get; private set; }
    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        WriteIndented = true, PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static AppConfiguration Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        int schema = 1;
        foreach (var property in document.RootElement.EnumerateObject())
            if (property.Name.Equals("SchemaVersion", StringComparison.OrdinalIgnoreCase)) schema = property.Value.GetInt32();
        if (schema is < 1 or > AppConfiguration.CurrentSchema) throw new InvalidDataException("Versão de configuração não suportada.");
        var config = JsonSerializer.Deserialize<AppConfiguration>(json, JsonOptions) ?? throw new InvalidDataException("Configuração vazia.");
        if (schema == 1) config = config with { SchemaVersion = 2, StartWithWindows = false };
        ConfigurationValidator.Validate(config);
        return config;
    }

    public async Task<AppConfiguration> LoadAsync(CancellationToken cancellationToken = default)
    {
        LastWarning = null;
        if (!File.Exists(FilePath)) return new();
        try { return Parse(await File.ReadAllTextAsync(FilePath, cancellationToken)); }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
        {
            LastWarning = "Configuração inválida/inacessível; padrões seguros carregados. Original preservado.";
            // Do not rename/delete the original on read. Save creates a recoverable backup.
            return new();
        }
    }

    public async Task SaveAsync(AppConfiguration config, CancellationToken cancellationToken = default)
    {
        ConfigurationValidator.Validate(config);
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $"settings.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, config, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(true);
            }
            if (File.Exists(FilePath)) File.Replace(temporary, FilePath, FilePath + ".bak", true);
            else File.Move(temporary, FilePath);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public static class Presets
{
    public static List<DisplayProfile> Create(IReadOnlyList<SensorDescriptor> catalog)
    {
        SensorBinding Find(string device, MetricKind kind)
        {
            var candidates = catalog.Where(s => s.Kind == kind &&
                (device == "cpu" ? IsCpu(s) : s.DeviceName.Contains(device, StringComparison.OrdinalIgnoreCase))).ToArray();
            if (device == "cpu")
            {
                // Multiple CPU packages must remain ambiguous; never choose by enumeration order.
                if (candidates.Select(s => s.DeviceId).Distinct().Count() > 1) return new($"unbound:{device}:{kind}", kind);
                if (candidates.Length > 0)
                {
                    var rank = candidates.Min(s => CpuRank(s.Name));
                    candidates = candidates.Where(s => CpuRank(s.Name) == rank).ToArray();
                }
            }
            return new(candidates.Length == 1 ? candidates[0].Id : $"unbound:{device}:{kind}", kind);
        }
        var cpu = Find("cpu", MetricKind.Temperature);
        var gpuA = Find("RTX 3070", MetricKind.Temperature);
        var gpuB = Find("RTX 3060 Ti", MetricKind.Temperature);
        return
        [
            new() { Name = "Misto · CPU / RTX 3070 / RTX 3060 Ti", Bar = cpu, Top = gpuA, Bottom = gpuB, Favorite = true },
            new() { Name = "CPU", Bar = cpu, Top = cpu, Bottom = Find("cpu", MetricKind.Power) },
            new() { Name = "RTX 3070", Bar = gpuA, Top = gpuA, Bottom = Find("RTX 3070", MetricKind.Power) },
            new() { Name = "RTX 3060 Ti", Bar = gpuB, Top = gpuB, Bottom = Find("RTX 3060 Ti", MetricKind.Power) }
        ];
    }

    private static bool IsCpu(SensorDescriptor sensor) => sensor.DeviceId == "sim:cpu" ||
        sensor.Source == "LHM" && (sensor.DeviceId.Contains("/intelcpu/", StringComparison.OrdinalIgnoreCase) ||
            sensor.DeviceId.Contains("/amdcpu/", StringComparison.OrdinalIgnoreCase) || sensor.DeviceId.Contains("/cpu/", StringComparison.OrdinalIgnoreCase));
    private static int CpuRank(string name) => name.Contains("Package", StringComparison.OrdinalIgnoreCase) ? 0 :
        name.Contains("Tctl", StringComparison.OrdinalIgnoreCase) ? 1 :
        name.Equals("Core Max", StringComparison.OrdinalIgnoreCase) ? 2 :
        name.Equals("Core Average", StringComparison.OrdinalIgnoreCase) ? 3 : 10;
}

public sealed class ProfileRotation(TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private long _start = (clock ?? TimeProvider.System).GetTimestamp();
    private Guid? _current;
    public DisplayProfile? Select(AppConfiguration config)
    {
        var enabled = config.Profiles.Where(p => p.Enabled).ToArray();
        if (enabled.Length == 0) return null;
        var current = enabled.FirstOrDefault(p => p.Id == _current) ??
            enabled.FirstOrDefault(p => p.Id == config.ActiveProfileId) ?? enabled[0];
        if (_current != current.Id) { _current = current.Id; _start = _clock.GetTimestamp(); }
        if (!config.RotateProfiles)
        {
            var chosen = enabled.FirstOrDefault(p => p.Id == config.ActiveProfileId) ?? current;
            _current = chosen.Id; _start = _clock.GetTimestamp(); return chosen;
        }
        if (_clock.GetElapsedTime(_start).TotalSeconds >= current.DurationSeconds)
        {
            current = enabled[(Array.IndexOf(enabled, current) + 1) % enabled.Length];
            _current = current.Id; _start = _clock.GetTimestamp();
        }
        return current;
    }
}
