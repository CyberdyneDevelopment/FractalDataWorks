using System;
using System.Globalization;
using Fdw.Abstractions;

namespace Fdw.Data;

/// <summary>
/// What a number is among the values a record holds, and the form it takes as a key, so equal numbers are one key whatever their .NET types
/// (FDW-8053).
/// </summary>
/// <remarks>
/// <see cref="KeyValuesComparer"/>, which the Federated data set's join and the Graph's key comparisons (merge join, lookup, distinct, latest by) use,
/// matches and hashes numbers in the form
/// <see cref="AsKey"/> gives. The row reader the file connection uses asks <see cref="IsNumber"/> and compares the numbers itself.
/// </remarks>
public static class NumberValues
{
    /// <summary>Gets whether a value is a number: an integer of any width, a float, a double or a decimal.</summary>
    /// <param name="value">The value.</param>
    /// <returns>True for a number; false for anything else, text that reads as a number included.</returns>
    public static bool IsNumber(object value) =>
        value is sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal;

    /// <summary>Turns a key value into the form it is matched and hashed in.</summary>
    /// <param name="value">The key value.</param>
    /// <returns>
    /// A decimal for a number, keeping of a float or double the significant digits that conversion keeps; the double itself for a float or
    /// double no decimal holds (not finite, or too large); a value that is not a number as it is.
    /// </returns>
    public static object AsKey(object value)
    {
        if (!IsNumber(value))
            return value;

        if (value is float or double)
        {
            var real = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            return double.IsFinite(real) && Math.Abs(real) < (double)decimal.MaxValue ? DecimalValues.FromDouble(real) : real;
        }

        return Convert.ToDecimal(value, CultureInfo.InvariantCulture);
    }
}
