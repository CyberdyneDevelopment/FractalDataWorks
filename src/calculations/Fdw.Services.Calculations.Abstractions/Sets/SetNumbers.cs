using System;
using System.Globalization;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Calculations.Abstractions.Sets;

/// <summary>Reads a stored value as an exact number the way the calculation engine does: a decimal or a whole number, never a floating-point value.</summary>
public static class SetNumbers
{
    private static readonly Type[] IntegerTypes =
    [
        typeof(byte), typeof(sbyte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong),
    ];

    /// <summary>Reads one value.</summary>
    /// <param name="output">The output the read belongs to, for a refusal.</param>
    /// <param name="column">The column the value came from, for a refusal.</param>
    /// <param name="raw">The value.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The number, null when the value is empty, or the refusal.</returns>
    [ReturnsResultCodes(22028)]
    public static Result<decimal?> Read(string output, string column, object? raw, ILogger logger)
    {
        if (raw is null || raw is DBNull)
        {
            return Result<decimal?>.NoValue();
        }

        if (raw is decimal exact)
        {
            return Result<decimal?>.Succeeded(exact);
        }

        return Array.IndexOf(IntegerTypes, raw.GetType()) >= 0
            ? Result<decimal?>.Succeeded(Convert.ToDecimal(raw, CultureInfo.InvariantCulture))
            : SetFailure.Of<decimal?>("SetValueNotNumeric", logger, output, $"column '{column}' holds a {raw.GetType().Name}; only decimal and whole-number values are exact");
    }
}
