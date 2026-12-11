using System.Collections.ObjectModel;
using Mach1.Core;

namespace Mach1.Desktop;

public sealed record MetricChoice(MetricKind Kind, string Label);
public sealed record DeviceChoice(string DeviceId, string Label);

/// <summary>Presentation only; persisted bindings remain the exact stable sensor ID.</summary>
public sealed class MetricPicker : Observable
{
    private IReadOnlyList<SensorDescriptor> _catalog = [];
    private MetricKind _kind;
    private string? _deviceId;
    private SensorBinding? _original;
    private bool _updating;
    public IReadOnlyList<MetricChoice> Metrics { get; } = [new(MetricKind.Temperature, "Temperatura · °C"), new(MetricKind.Power, "Potência · W"), new(MetricKind.Load, "Uso · %")];
    public ObservableCollection<DeviceChoice> Devices { get; } = [];
    public MetricKind Kind { get => _kind; set { if (Set(ref _kind, value) && !_updating) Rebuild(); } }
    public string? DeviceId { get => _deviceId; set { if (Set(ref _deviceId, value) && !_updating) Changed(nameof(Preview)); } }
    public string Preview => Resolve() is { } binding ? _catalog.First(s => s.Id == binding.SensorId).Name : "Selecione um dispositivo com essa métrica.";

    public void SetBinding(SensorBinding binding)
    {
        _original = binding;
        _updating = true;
        _kind = binding.Kind;
        _deviceId = _catalog.FirstOrDefault(s => s.Id == binding.SensorId && s.Kind == binding.Kind)?.DeviceId;
        _updating = false;
        Changed(nameof(Kind)); Changed(nameof(DeviceId)); Rebuild();
    }
    public void UpdateCatalog(IReadOnlyList<SensorDescriptor> catalog)
    {
        var current = _deviceId;
        _catalog = catalog;
        if (current is null && _original is { } original)
            current = catalog.FirstOrDefault(s => s.Id == original.SensorId && s.Kind == original.Kind)?.DeviceId;
        _deviceId = current;
        Rebuild();
    }
    private void Rebuild()
    {
        var keep = _deviceId;
        var options = _catalog.Where(s => s.Kind == Kind).GroupBy(s => s.DeviceId)
            .Where(g => g.Count() == 1).Select(g => new DeviceChoice(g.Key, g.First().DeviceName))
            .OrderBy(d => d.Label, StringComparer.OrdinalIgnoreCase).ToArray();
        _updating = true;
        Devices.Clear(); foreach (var option in options) Devices.Add(option);
        _deviceId = options.Any(o => o.DeviceId == keep) ? keep : null;
        _updating = false; Changed(nameof(DeviceId)); Changed(nameof(Preview));
    }
    public SensorBinding? Resolve()
    {
        var matches = _catalog.Where(s => s.Kind == Kind && s.DeviceId == DeviceId).ToArray();
        return matches.Length == 1 ? new(matches[0].Id, Kind) : null;
    }
}
