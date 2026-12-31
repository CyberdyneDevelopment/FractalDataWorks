using System;
using System.Globalization;

namespace Fdw.Abstractions;

/// <summary>
/// Turns a number into a <see cref="decimal"/> with the same value on every framework (FDW-8383).
/// </summary>
/// <remarks>
/// <para>
/// Why not the framework's own conversion: up to .NET 10 a <see cref="double"/> became a decimal of at most 15 significant digits, so
/// <c>123.45</c> gave <c>123.45</c>. On .NET 11 it gives <c>123.45000000000000284217094304</c>. A value stored, compared or used as a key
/// would then depend on the framework of the host that converted it.
/// </para>
/// <para>
/// Why these steps and not a format to 15 digits read back: the .NET 10 conversion scales the number in double arithmetic and rounds what
/// that gives, half to even. Formatting rounds the number itself, which answers another last digit for some doubles
/// (<c>0.7236478721949026</c> gives <c>...902</c> here and <c>...903</c> formatted).
/// </para>
/// </remarks>
public static class DecimalValues
{
    // The significant digits a double and a float keep.
    private const int DoubleDigits = 15;
    private const int FloatDigits = 7;

    // The largest scale a decimal has.
    private const int MaxScale = 28;

    // The exponents, as a fraction from a half up to one times a power of two, outside which a number is zero or too large as a decimal.
    private const int MinExponent = -94;
    private const int MaxExponent = 96;

    // The powers of ten the scaling multiplies or divides by; each is the double nearest to it.
    private static readonly double[] PowersOfTen =
    [
        1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9,
        1e10, 1e11, 1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19,
        1e20, 1e21, 1e22, 1e23, 1e24, 1e25, 1e26, 1e27, 1e28,
    ];

    /// <summary>Turns a double into a decimal of at most 15 significant digits.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The decimal; zero for a number too small for one.</returns>
    /// <exception cref="OverflowException">The number is not finite, or is too large for a decimal.</exception>
    public static decimal FromDouble(double value) => Rounded(value, DoubleDigits);

    /// <summary>Turns a float into a decimal of at most 7 significant digits.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The decimal; zero for a number too small for one.</returns>
    /// <exception cref="OverflowException">The number is not finite, or is too large for a decimal.</exception>
    public static decimal FromSingle(float value) => Rounded(value, FloatDigits);

    /// <summary>
    /// Turns any value <see cref="Convert.ToDecimal(object, IFormatProvider)"/> takes into a decimal, with the invariant culture: a double
    /// or a float as <see cref="FromDouble"/> and <see cref="FromSingle"/> do, and every other value as that method does.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The decimal; zero for <see langword="null"/>, as that method answers.</returns>
    /// <exception cref="OverflowException">The number is not finite, or is too large for a decimal.</exception>
    /// <exception cref="FormatException">The value is text that is not a number.</exception>
    /// <exception cref="InvalidCastException">The value has no conversion to a decimal.</exception>
    public static decimal From(object? value)
    {
        if (value is double real)
        {
            return FromDouble(real);
        }

        return value is float single ? FromSingle(single) : Convert.ToDecimal(value, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Turns a value into <paramref name="type"/> as <see cref="Convert.ChangeType(object, Type, IFormatProvider)"/> does with the
    /// invariant culture, except that a double or a float becomes a decimal as <see cref="From"/> does.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="type">The type to turn it into.</param>
    /// <returns>The converted value.</returns>
    /// <exception cref="OverflowException">The number is out of the type's range.</exception>
    /// <exception cref="FormatException">The value is text the type cannot be read from.</exception>
    /// <exception cref="InvalidCastException">The value has no conversion to the type.</exception>
    public static object? ChangeType(object? value, Type type) =>
        type == typeof(decimal) && value is double or float
            ? From(value)
            : Convert.ChangeType(value, type, CultureInfo.InvariantCulture);

    private static decimal Rounded(double value, int digits)
    {
        // The exponent bits of a number that is not finite are the largest there are, so it is refused here too.
        var exponent = (int)((BitConverter.DoubleToInt64Bits(value) >> 52) & 0x7FF) - 1022;
        if (exponent < MinExponent)
        {
            return 0m;
        }

        if (exponent > MaxExponent)
        {
            throw new OverflowException("The number is not finite, or is too large for a decimal.");
        }

        // 19728 / 65536 is the base-10 logarithm of two, so this is the scale that leaves about that many digits before the point.
        var scaled = Math.Abs(value);
        var scale = digits - 1 - ((exponent * 19728) >> 16);
        if (scale >= 0)
        {
            scale = Math.Min(scale, MaxScale);
            scaled *= PowersOfTen[scale];
        }
        else if (scale != -1 || scaled >= PowersOfTen[digits])
        {
            scaled /= PowersOfTen[-scale];
        }
        else
        {
            scale = 0;
        }

        if (scaled < PowersOfTen[digits - 1] && scale < MaxScale)
        {
            scaled *= 10;
            scale++;
        }

        var whole = (long)scaled;
        var rest = scaled - whole;
        if (rest > 0.5 || (rest >= 0.5 && (whole & 1) != 0))
        {
            whole++;
        }

        return whole == 0 ? 0m : Scaled(whole, scale, value < 0);
    }

    // The decimal a whole number and its scale state, with no zeros at the end of its fraction.
    private static decimal Scaled(long whole, int scale, bool negative)
    {
        while (scale > 0 && whole % 10 == 0)
        {
            whole /= 10;
            scale--;
        }

        var result = new decimal(unchecked((int)whole), unchecked((int)(whole >> 32)), 0, negative, (byte)Math.Max(scale, 0));
        for (; scale < 0; scale++)
        {
            result *= 10m;
        }

        return result;
    }
}
