namespace Mach1.Core;

public enum TemperatureUnit { Celsius, Fahrenheit }
public enum MetricKind { Temperature, Power, Load }

/// <summary>Only known commands can reach a transport. There is no raw report API.</summary>
public abstract record DisplayCommand
{
    private DisplayCommand() { }
    public sealed record Update(DisplayFrame Frame) : DisplayCommand;
    public sealed record Off : DisplayCommand;
}

public sealed record DisplayFrame(double Top, double Bottom, int BarLevel, TemperatureUnit Unit);

public static class DisplayEncoder
{
    public const int ReportLength = 64;
    public const byte ReportId = 0x07;

    public static int Round(double value)
    {
        if (!double.IsFinite(value) || value < 0 || value >= 999.5)
            throw new ArgumentOutOfRangeException(nameof(value), "O visor aceita 0 a 999 após arredondamento.");
        return (int)Math.Floor(value + 0.5);
    }

    public static double ConvertTemperature(double celsius, TemperatureUnit unit) => unit switch
    {
        TemperatureUnit.Celsius => celsius,
        TemperatureUnit.Fahrenheit => celsius * 9 / 5 + 32,
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };

    public static int SafeTemperatureBar(double celsius)
    {
        if (!double.IsFinite(celsius) || celsius < 0 || celsius > 130)
            throw new ArgumentOutOfRangeException(nameof(celsius));
        return Math.Clamp((int)Math.Floor(celsius + 0.5) / 10, 3, 5);
    }

    public static int NormalizedBar(double value, double min, double max)
    {
        if (!double.IsFinite(value) || !double.IsFinite(min) || !double.IsFinite(max) || min >= max)
            throw new ArgumentException("Faixa da barra inválida.");
        var ratio = Math.Clamp((value - min) / (max - min), 0, 1);
        return ratio < 1.0 / 3 ? 3 : ratio < 2.0 / 3 ? 4 : 5;
    }

    public static byte[] Encode(DisplayCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var bytes = new byte[ReportLength];
        bytes[0] = ReportId;
        if (command is DisplayCommand.Off) return bytes;
        if (command is not DisplayCommand.Update update)
            throw new ArgumentException("Comando não permitido.");
        var frame = update.Frame ?? throw new ArgumentException("Frame ausente.");
        if (frame.BarLevel is < 3 or > 5 || !Enum.IsDefined(frame.Unit))
            throw new ArgumentException("Barra ou unidade fora da lista segura.");
        WriteDigits(bytes, 1, Round(frame.Top));
        bytes[4] = (byte)((frame.BarLevel << 4) | (frame.Unit == TemperatureUnit.Fahrenheit ? 1 : 0));
        WriteDigits(bytes, 5, Round(frame.Bottom));
        return bytes;
    }

    private static void WriteDigits(byte[] bytes, int index, int number)
    {
        bytes[index] = (byte)(number / 100);
        bytes[index + 1] = (byte)(number / 10 % 10);
        bytes[index + 2] = (byte)(number % 10);
    }
}
