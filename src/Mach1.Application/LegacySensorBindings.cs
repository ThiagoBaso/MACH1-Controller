using Mach1.Core;

namespace Mach1.Application;

/// <summary>Only replaces the application's original demonstration IDs, never an existing real binding.</summary>
public static class LegacySensorBindings
{
    public static DisplayProfile BindAvailable(DisplayProfile profile, IReadOnlyList<SensorDescriptor> catalog)
    {
        var presets = Presets.Create(catalog);
        SensorBinding Resolve(SensorBinding binding)
        {
            var mapping = binding.SensorId switch
            {
                "sim:cpu:Temperature" => presets[1].Top,
                "sim:cpu:Power" => presets[1].Bottom,
                "sim:gpu-a:Temperature" => presets[2].Top,
                "sim:gpu-a:Power" => presets[2].Bottom,
                "sim:gpu-b:Temperature" => presets[3].Top,
                "sim:gpu-b:Power" => presets[3].Bottom,
                _ => binding
            };
            if (mapping == binding || mapping.Kind != binding.Kind || mapping.SensorId.StartsWith("unbound:", StringComparison.Ordinal) ||
                mapping.SensorId.StartsWith("sim:", StringComparison.Ordinal)) return binding;
            return mapping;
        }
        return profile with { Bar = Resolve(profile.Bar), Top = Resolve(profile.Top), Bottom = Resolve(profile.Bottom) };
    }
}
