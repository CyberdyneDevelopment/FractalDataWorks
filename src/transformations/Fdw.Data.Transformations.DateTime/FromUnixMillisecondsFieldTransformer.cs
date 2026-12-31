using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.Transformations;

/// <summary>
/// Converts an epoch-milliseconds numeric value to <see cref="DateTimeOffset"/> via
/// <see cref="DateTimeOffset.FromUnixTimeMilliseconds"/>.
/// Fails with a non-success result if the input is null or not convertible to a <see langword="long"/>.
/// </summary>
[TypeOption(typeof(TransformationTypes), "FromUnixMilliseconds")]
public sealed class FromUnixMillisecondsFieldTransformer : FieldTransformationBase
{
    private static readonly ILogger<FromUnixMillisecondsFieldTransformer> Logger = NullLogger<FromUnixMillisecondsFieldTransformer>.Instance;

    /// <summary>
    /// Initializes a new instance of the <see cref="FromUnixMillisecondsFieldTransformer"/> class.
    /// </summary>
    public FromUnixMillisecondsFieldTransformer()
        : base(
            name: "FromUnixMilliseconds",
            displayName: "From Unix Milliseconds",
            description: "Converts an epoch-milliseconds long (or long-convertible string) to DateTimeOffset. Fails if input is null or not convertible to long.",
            category: "DateTime",
            supportsBatching: true)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(21000, 21104)]
    public override Task<Result<object?>> Transform(
        object? input,
        TransformationContext context,
        CancellationToken cancellationToken = default)
    {
        if (input is null)
        {
            return Task.FromResult<Result<object?>>(Failure.From(FieldTransformerLog<FromUnixMillisecondsFieldTransformer>.InputIsNull(Logger)));
        }

        if (WholeNumberInputKinds.Read(input) is not { } epochMs)
        {
            return Task.FromResult<Result<object?>>(Failure.From(FieldTransformerLog<FromUnixMillisecondsFieldTransformer>.InputNotConvertibleToLong(Logger, input.GetType().Name)));
        }

        return Task.FromResult(((object?)DateTimeOffset.FromUnixTimeMilliseconds(epochMs)) is { } found ? Result<object?>.Succeeded(found) : Result<object?>.NoValue());
    }
}
