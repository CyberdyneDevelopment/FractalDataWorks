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
/// Converts a string field value to lowercase using invariant culture.
/// </summary>
[TypeOption(typeof(TransformationTypes), "ToLower")]
public sealed class ToLowerFieldTransformer : FieldTransformationBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ToLowerFieldTransformer"/> class.
    /// </summary>
    public ToLowerFieldTransformer()
        : base(
            name: "ToLower",
            displayName: "To Lower",
            description: "Converts a string value to lowercase using invariant culture.",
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

        return Task.FromResult(Result<object?>.Succeeded(value.ToLower(CultureInfo.InvariantCulture)));
    }
}
