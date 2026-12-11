using Mach1.Core;

namespace Mach1.Sensors;

/// <summary>Shows one aggregate CPU temperature per processor, preserving the LHM ID used in saved profiles.</summary>
public static class CpuSensorFilter
{
    public static IReadOnlyList<SensorReading> Apply(IReadOnlyList<SensorReading> input)
    {
        var output = new List<SensorReading>();
        foreach (var group in input.GroupBy(r => r.Sensor.DeviceId))
        {
            var candidates = group.Where(r => r.Sensor.Kind == MetricKind.Temperature && Rank(r.Sensor.Name) < 100).ToArray();
            if (candidates.Length > 0)
            {
                var rank = candidates.Min(r => Rank(r.Sensor.Name));
                var selected = candidates.Where(r => Rank(r.Sensor.Name) == rank).ToArray();
                // Never guess when there are multiple sensors with the same priority.
                if (selected.Length == 1) output.Add(selected[0]);
            }
            // Keep useful aggregate metrics only. A CPU package reporting zero power is
            // not a credible live CPU reading and is not offered as real telemetry.
            foreach (var reading in group.Where(r => r.Sensor.Kind == MetricKind.Load && r.Sensor.Name.Equals("CPU Total", StringComparison.OrdinalIgnoreCase))) output.Add(reading);
            foreach (var reading in group.Where(r => r.Sensor.Kind == MetricKind.Power && r.Sensor.Name.Equals("CPU Package", StringComparison.OrdinalIgnoreCase)))
                output.Add(reading.Value is <= 0 ? reading with { Value = null, Error = "Potência da CPU indisponível ou inválida." } : reading);
        }
        return output;
    }

    private static int Rank(string name) => name.Equals("CPU Package", StringComparison.OrdinalIgnoreCase) || name.Equals("Package", StringComparison.OrdinalIgnoreCase) ? 0 :
        name.Contains("Tctl/Tdie", StringComparison.OrdinalIgnoreCase) ? 1 : name.Equals("CPU Tdie", StringComparison.OrdinalIgnoreCase) ? 2 :
        name.Equals("Core Max", StringComparison.OrdinalIgnoreCase) ? 3 : name.Equals("Core Average", StringComparison.OrdinalIgnoreCase) ? 4 : 100;
}
