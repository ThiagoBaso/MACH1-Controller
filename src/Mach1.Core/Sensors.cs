namespace Mach1.Core;

public sealed record SensorDescriptor(string Id, string DeviceId, string DeviceName,
    string Name, MetricKind Kind, string Source, string? PciBusId = null)
{
    public string Label => $"{DeviceName} · {Name} · {Unit} [{Source}]";
    public string Unit => Kind switch { MetricKind.Temperature => "°C", MetricKind.Power => "W", _ => "%" };
    public override string ToString() => Label;
}

public sealed record SensorReading(SensorDescriptor Sensor, double? Value, DateTimeOffset Timestamp,
    string? Error = null)
{
    public bool IsValid(DateTimeOffset now, TimeSpan maxAge) =>
        Error is null && Value is { } value && double.IsFinite(value) &&
        Timestamp <= now && now - Timestamp <= maxAge && value >= 0 &&
        value <= (Sensor.Kind switch { MetricKind.Temperature => 130, MetricKind.Load => 100, _ => 5000 });
}

public interface ISensorProvider : IDisposable
{
    Task<IReadOnlyList<SensorReading>> ReadAsync(CancellationToken cancellationToken);
    string Status { get; }
}

public sealed record SensorBinding(string SensorId, MetricKind Kind);

public sealed record DisplayProfile
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; init; } = "Novo perfil";
    public SensorBinding Bar { get; init; } = new("unbound:cpu", MetricKind.Temperature);
    public SensorBinding Top { get; init; } = new("unbound:3070", MetricKind.Temperature);
    public SensorBinding Bottom { get; init; } = new("unbound:3060ti", MetricKind.Temperature);
    public TemperatureUnit Unit { get; init; }
    public bool Enabled { get; init; } = true;
    public bool Favorite { get; init; }
    public int DurationSeconds { get; init; } = 5;
    public double BarMin { get; init; } = 0;
    public double BarMax { get; init; } = 100;
    public override string ToString() => (Favorite ? "★ " : "") + Name + (Enabled ? "" : " (desativado)");
}

public sealed record FrameResult(DisplayFrame? Frame, string Message, bool UnitMismatch, bool BarSaturated)
{
    public bool Success => Frame is not null;
}

public static class ProfileEvaluator
{
    public static FrameResult Evaluate(DisplayProfile profile, IReadOnlyList<SensorReading> readings,
        DateTimeOffset now)
    {
        var bindings = new[] { profile.Bar, profile.Top, profile.Bottom };
        var selected = new List<SensorReading>();
        var roles = new[] { "Barra", "Número superior", "Número inferior" };
        for (var index = 0; index < bindings.Length; index++)
        {
            var binding = bindings[index];
            var matches = readings.Where(r => r.Sensor.Id == binding.SensorId && r.Sensor.Kind == binding.Kind).ToArray();
            if (matches.Length != 1)
            {
                var reason = binding.SensorId.StartsWith("sim:", StringComparison.Ordinal) && readings.Any(r => !r.Sensor.Id.StartsWith("sim:", StringComparison.Ordinal))
                    ? "vínculo demonstrativo; selecione um sensor real e salve o perfil."
                    : matches.Length == 0 ? "sensor não encontrado; selecione um sensor disponível e salve o perfil."
                    : "mais de uma leitura para a mesma identidade; atualização bloqueada.";
                return new(null, $"{roles[index]}: {reason}", false, false);
            }
            if (!matches[0].IsValid(now, TimeSpan.FromSeconds(5)))
            {
                var reading = matches[0];
                var reason = reading.Value is null ? "não forneceu leitura" : reading.Timestamp > now || now - reading.Timestamp > TimeSpan.FromSeconds(5)
                    ? "está com a leitura expirada" : "forneceu um valor inválido";
                return new(null, $"{roles[index]}: {reading.Sensor.DeviceName} / {reading.Sensor.Name} {reason}. Nenhum pacote será enviado.", false, false);
            }
            selected.Add(matches[0]);
        }
        try
        {
            var barValue = selected[0].Value!.Value;
            var bar = profile.Bar.Kind == MetricKind.Temperature
                ? DisplayEncoder.SafeTemperatureBar(barValue)
                : DisplayEncoder.NormalizedBar(barValue, profile.BarMin, profile.BarMax);
            double Number(int index) => bindings[index].Kind == MetricKind.Temperature
                ? DisplayEncoder.ConvertTemperature(selected[index].Value!.Value, profile.Unit)
                : selected[index].Value!.Value;
            var frame = new DisplayFrame(Number(1), Number(2), bar, profile.Unit);
            DisplayEncoder.Encode(new DisplayCommand.Update(frame));
            return new(frame, "Leituras válidas", profile.Bottom.Kind != MetricKind.Power || profile.Top.Kind != MetricKind.Temperature,
                profile.Bar.Kind == MetricKind.Temperature && (barValue < 30 || barValue >= 59.5));
        }
        catch (ArgumentException)
        {
            return new(null, "Valor não representável no visor ou faixa da barra inválida.", false, false);
        }
    }
}
