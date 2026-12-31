using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions;

namespace Fdw.Data.Transformations;

/// <summary>
/// When the input is null or empty string, returns a typed default value parsed from configuration.
/// </summary>
[TypeOption(typeof(TransformationTypes), "NullToDefault")]
public sealed class NullToDefaultFieldTransformer : FieldTransformationBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NullToDefaultFieldTransformer"/> class.
    /// </summary>
    public NullToDefaultFieldTransformer()
        : base(
            name: "NullToDefault",
            displayName: "Null to Default",
            description: "When the input is null or empty string, returns a typed default value.",
            category: "Conditional",
            supportsBatching: true,
            new OperationParameterDefinition
            {
                Name = "defaultValue",
                Kind = "Scalar",
                IsRequired = true,
                DisplayName = "Default Value",
                HelpText = "The default value to return when the input is null or empty."
            },
            new OperationParameterDefinition
            {
                Name = "type",
                Kind = "Scalar",
                IsRequired = true,
                DisplayName = "Type",
                HelpText = "The type to parse the default value as (String, Decimal, Int, Bool)."
            })
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public override Task<Result<object?>> Transform(
        object? input,
        TransformationContext context,
        CancellationToken cancellationToken = default)
    {
        var isNullOrEmpty = input is null
            || (input is string s && string.Equals(s, string.Empty, StringComparison.Ordinal));

        if (!isNullOrEmpty)
        {
            return Task.FromResult(input is null ? Result<object?>.NoValue() : Result<object?>.Succeeded(input));
        }

        if (!context.Parameters.TryGetValue("defaultValue", out var defaultValue)
            || !context.Parameters.TryGetValue("type", out var type))
        {
            return Task.FromResult(Result<object?>.NoValue());
        }

        var parsed = ParseDefault(defaultValue, type);

        return Task.FromResult(parsed is null ? Result<object?>.NoValue() : Result<object?>.Succeeded(parsed));
    }

    private static object? ParseDefault(string defaultValue, string type)
    {
        if (string.Equals(type, "String", StringComparison.OrdinalIgnoreCase))
        {
            return defaultValue;
        }

        if (string.Equals(type, "Decimal", StringComparison.OrdinalIgnoreCase))
        {
            return decimal.TryParse(defaultValue, NumberStyles.Number, CultureInfo.InvariantCulture, out var d)
                ? (object)d
                : null;
        }

        if (string.Equals(type, "Int", StringComparison.OrdinalIgnoreCase))
        {
            return int.TryParse(defaultValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)
                ? (object)i
                : null;
        }

        if (string.Equals(type, "Bool", StringComparison.OrdinalIgnoreCase))
        {
            return bool.TryParse(defaultValue, out var b)
                ? (object)b
                : null;
        }

        return null;
    }
}
