using System.Globalization;

namespace Fdw.Abstractions.Tests;

/// <summary>
/// FDW-8383: a double or a float becomes the same decimal on every framework, the one .NET 10 gave.
/// </summary>
public sealed class DecimalValuesTests
{
    private static string Text(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    // The expected text states the scale as well: a decimal's text has the zeros at the end of its fraction.
    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(123.45, "123.45")]
    [InlineData(1.005, "1.005")]
    [InlineData(0.1 + 0.2, "0.3")]
    [InlineData(100.0, "100")]
    [InlineData(-0.5, "-0.5")]
    [InlineData(1.0 / 3.0, "0.333333333333333")]
    [InlineData(2.0 / 3.0, "0.666666666666667")]
    [InlineData(0.7236478721949026, "0.723647872194902")]
    [InlineData(-854627366.6625565, "-854627366.662556")]
    [InlineData(92434304956.35034, "92434304956.3504")]
    [InlineData(1.320157647181865, "1.32015764718186")]
    [InlineData(123456789012345678.0, "123456789012346000")]
    [InlineData(999999999999999.9, "1000000000000000")]
    [InlineData(1e15, "1000000000000000")]
    [InlineData(1e20, "100000000000000000000")]
    [InlineData(7.9e28, "79000000000000000000000000000")]
    [InlineData(7.922816251426433e28, "79228162514264300000000000000")]
    [InlineData(1e-28, "0.0000000000000000000000000001")]
    [InlineData(1e-29, "0")]
    [InlineData(0.0, "0")]
    public void ADoubleBecomesTheSameDecimalOnEveryFramework(double value, string expected)
    {
        Text(DecimalValues.FromDouble(value)).ShouldBe(expected);
        Text(DecimalValues.From(value)).ShouldBe(expected);
    }

    // Its own test: xUnit reads -0.0 and 0.0 as the same row.
    [Fact]
    [Trait("Priority", "P1")]
    public void ANegativeZeroBecomesZero() => decimal.GetBits(DecimalValues.FromDouble(-0.0)).ShouldBe([0, 0, 0, 0]);

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(123.45f, "123.45")]
    [InlineData(0.1f, "0.1")]
    [InlineData(1f / 3f, "0.3333333")]
    [InlineData(16777216f, "16777220")]
    [InlineData(1e20f, "100000000000000000000")]
    [InlineData(1e-28f, "0.0000000000000000000000000001")]
    [InlineData(3.1415927f, "3.141593")]
    [InlineData(-0.5f, "-0.5")]
    public void AFloatBecomesTheSameDecimalOnEveryFramework(float value, string expected)
    {
        Text(DecimalValues.FromSingle(value)).ShouldBe(expected);
        Text(DecimalValues.From(value)).ShouldBe(expected);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(7.922816251426434e28)]
    [InlineData(-1e29)]
    [InlineData(double.MaxValue)]
    public void ADoubleNoDecimalHoldsOverflows(double value)
        => Should.Throw<OverflowException>(() => DecimalValues.FromDouble(value));

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.MaxValue)]
    public void AFloatNoDecimalHoldsOverflows(float value)
        => Should.Throw<OverflowException>(() => DecimalValues.FromSingle(value));

    [Fact]
    [Trait("Priority", "P1")]
    public void AnyOtherValueIsConvertedAsConvertDoes()
    {
        DecimalValues.From(null).ShouldBe(0m);
        DecimalValues.From(42L).ShouldBe(42m);
        DecimalValues.From(true).ShouldBe(1m);
        Text(DecimalValues.From(1.50m)).ShouldBe("1.50");
        Text(DecimalValues.From("1234.50")).ShouldBe("1234.50");
        Should.Throw<FormatException>(() => DecimalValues.From("not a number"));
        Should.Throw<InvalidCastException>(() => DecimalValues.From(DateTime.UnixEpoch));
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void ChangeTypeConvertsADoubleOrAFloatToADecimalAndLeavesEveryOtherConversionAsItIs()
    {
        Text(DecimalValues.ChangeType(123.45, typeof(decimal)).ShouldBeOfType<decimal>()).ShouldBe("123.45");
        Text(DecimalValues.ChangeType(123.45f, typeof(decimal)).ShouldBeOfType<decimal>()).ShouldBe("123.45");
        DecimalValues.ChangeType("7", typeof(int)).ShouldBe(7);
        DecimalValues.ChangeType(2.5, typeof(string)).ShouldBe("2.5");
        Should.Throw<InvalidCastException>(() => DecimalValues.ChangeType(null, typeof(decimal)));
        Should.Throw<InvalidCastException>(() => DecimalValues.ChangeType(1.5, typeof(decimal?)));
    }
}
