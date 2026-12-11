using Mach1.Core;
using Xunit;

namespace Mach1.Tests;

public sealed class EncoderTests
{
    [Theory]
    [InlineData(36, 4, 3, TemperatureUnit.Celsius, "07 00 03 06 30 00 00 04")]
    [InlineData(39, 50, 3, TemperatureUnit.Celsius, "07 00 03 09 30 00 05 00")]
    [InlineData(95, 2, 3, TemperatureUnit.Fahrenheit, "07 00 09 05 31 00 00 02")]
    [InlineData(48, 73, 4, TemperatureUnit.Celsius, "07 00 04 08 40 00 07 03")]
    [InlineData(52, 57, 5, TemperatureUnit.Celsius, "07 00 05 02 50 00 05 07")]
    [InlineData(999, 220, 5, TemperatureUnit.Fahrenheit, "07 09 09 09 51 02 02 00")]
    public void EveryByteMatchesKnownFrame(double top, double bottom, int bar, TemperatureUnit unit, string prefix)
    {
        var expected = Convert.FromHexString(prefix.Replace(" ", "")).Concat(new byte[56]).ToArray();
        var actual = DisplayEncoder.Encode(new DisplayCommand.Update(new(top, bottom, bar, unit)));
        Assert.Equal(64, actual.Length);
        for (var index = 0; index < 64; index++) Assert.Equal(expected[index], actual[index]);
    }

    [Fact]
    public void OffHasOnlyReportId()
    {
        var actual = DisplayEncoder.Encode(new DisplayCommand.Off());
        Assert.Equal(new byte[] { 7 }.Concat(new byte[63]), actual);
    }

    [Theory]
    [InlineData(0, 0)] [InlineData(1.49, 1)] [InlineData(1.5, 2)]
    [InlineData(998.5, 999)] [InlineData(999.49, 999)]
    public void HalfUp(double value, int expected) => Assert.Equal(expected, DisplayEncoder.Round(value));

    [Theory]
    [InlineData(-1)] [InlineData(999.5)] [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)] [InlineData(double.NegativeInfinity)]
    public void InvalidNumberNeverProducesAReport(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DisplayEncoder.Round(value));
        Assert.Throws<ArgumentOutOfRangeException>(() => DisplayEncoder.Encode(new DisplayCommand.Update(new(value, 1, 3, 0))));
        Assert.Throws<ArgumentOutOfRangeException>(() => DisplayEncoder.Encode(new DisplayCommand.Update(new(1, value, 3, 0))));
    }

    [Theory]
    [InlineData(0, 3)] [InlineData(29, 3)] [InlineData(39.49, 3)] [InlineData(39.5, 4)]
    [InlineData(49.5, 5)] [InlineData(90, 5)] [InlineData(130, 5)]
    public void BarSaturates(double temperature, int expected) => Assert.Equal(expected, DisplayEncoder.SafeTemperatureBar(temperature));

    [Theory]
    [InlineData(0)] [InlineData(2)] [InlineData(6)] [InlineData(9)]
    public void ExperimentalBarCannotBeEncoded(int level) => Assert.Throws<ArgumentException>(() =>
        DisplayEncoder.Encode(new DisplayCommand.Update(new(36, 4, level, 0))));

    [Fact]
    public void TemperatureConversionAndNormalization()
    {
        Assert.Equal(95, DisplayEncoder.ConvertTemperature(35, TemperatureUnit.Fahrenheit));
        Assert.Equal(35, DisplayEncoder.ConvertTemperature(35, TemperatureUnit.Celsius));
        Assert.Equal(3, DisplayEncoder.NormalizedBar(-5, 0, 100));
        Assert.Equal(4, DisplayEncoder.NormalizedBar(50, 0, 100));
        Assert.Equal(5, DisplayEncoder.NormalizedBar(500, 0, 100));
        Assert.Throws<ArgumentException>(() => DisplayEncoder.NormalizedBar(10, 1, 1));
        Assert.Throws<ArgumentException>(() => DisplayEncoder.NormalizedBar(double.NaN, 0, 100));
        Assert.Throws<ArgumentException>(() => DisplayEncoder.Encode(new DisplayCommand.Update(new(1, 2, 3, (TemperatureUnit)99))));
    }

    [Fact]
    public void All39StressRowsAreReproduced()
    {
        var rows = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "stress.csv")).Skip(1).Where(x => x.Length > 0).ToArray();
        Assert.Equal(39, rows.Length);
        foreach (var row in rows)
        {
            var cells = row.Split(',');
            var temperature = double.Parse(cells[2], System.Globalization.CultureInfo.InvariantCulture);
            var power = double.Parse(cells[3], System.Globalization.CultureInfo.InvariantCulture);
            var expected = Convert.FromHexString(cells[5].Replace(" ", "")).Concat(new byte[56]).ToArray();
            Assert.Equal(expected, DisplayEncoder.Encode(new DisplayCommand.Update(new(temperature, power, DisplayEncoder.SafeTemperatureBar(temperature), 0))));
        }
    }
}
