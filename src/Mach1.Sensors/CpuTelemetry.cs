using Mach1.Core;

namespace Mach1.Sensors;

public static class CpuTelemetry
{
    public static bool Valid(IReadOnlyList<SensorReading> readings, DateTimeOffset now) =>
        readings.Count <= 2 && readings.Select(r => r.Sensor.Id).Distinct(StringComparer.Ordinal).Count() == readings.Count &&
        readings.All(r => r.Sensor.Source == "LHM" && r.Sensor.Id.StartsWith("lhm:/", StringComparison.Ordinal) &&
            r.Sensor.Kind is MetricKind.Temperature or MetricKind.Power && r.IsValid(now, TimeSpan.FromSeconds(5)) &&
            (r.Sensor.Kind != MetricKind.Power || r.Value > 0));

    public static IReadOnlyList<SensorReading> Merge(IReadOnlyList<SensorReading> local, IReadOnlyList<SensorReading> elevated, DateTimeOffset now)
    {
        if (!Valid(elevated, now)) return local;
        return local.Select(row =>
        {
            var matches = elevated.Where(r => r.Sensor.Id == row.Sensor.Id && r.Sensor.Kind == row.Sensor.Kind && r.Sensor.DeviceId == row.Sensor.DeviceId).ToArray();
            return matches.Length == 1 && local.Count(r => r.Sensor.Id == row.Sensor.Id && r.Sensor.Kind == row.Sensor.Kind) == 1 ? matches[0] : row;
        }).ToArray();
    }
}
