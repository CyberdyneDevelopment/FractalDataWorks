using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Data.Transformations;

/// <summary>
/// Converts a string field value to uppercase using invariant culture.
/// </summary>
[TypeOption(typeof(TransformationTypes), "ToUpper")]
public sealed class ToUpperFieldTransformer : FieldTransformationBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ToUpperFieldTransformer"/> class.
    /// </summary>
    public ToUpperFieldTransformer()
        : base(
            name: "ToUpper",
            displayName: "To Upper",
            description: "Converts a string value to uppercase using invariant culture.",
            category: "String",
            supportsBatching: true)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public override Task<Result<object?>> Transform(
        object? input,
        TransformationContext context,
        CancellationToken cancellationToken = default)
    {
        if (input is null)
        {
            return Task.FromResult(Result<object?>.NoValue());
        }

        var value = input.ToString() ?? string.Empty;

        return Task.FromResult(Result<object?>.Succeeded(value.ToUpper(CultureInfo.InvariantCulture)));
    }
}
