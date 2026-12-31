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
/// Maps a boolean field value to one of two configured string labels.
/// </summary>
[TypeOption(typeof(TransformationTypes), "BoolToString")]
public sealed class BoolToStringFieldTransformer : FieldTransformationBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BoolToStringFieldTransformer"/> class.
    /// </summary>
    public BoolToStringFieldTransformer()
        : base(
            name: "BoolToString",
            displayName: "Bool to String",
            description: "Maps a boolean value to one of two configured string labels.",
            category: "Boolean",
            supportsBatching: true,
            new OperationParameterDefinition
            {
                Name = "trueLabel",
                Kind = "Scalar",
                IsRequired = true,
                DisplayName = "True Label",
                HelpText = "The string to return when the value is true."
            },
            new OperationParameterDefinition
            {
                Name = "falseLabel",
                Kind = "Scalar",
                IsRequired = true,
                DisplayName = "False Label",
                HelpText = "The string to return when the value is false."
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
        context.Parameters.TryGetValue("trueLabel", out var trueLabel);
        context.Parameters.TryGetValue("falseLabel", out var falseLabel);

        trueLabel ??= string.Empty;
        falseLabel ??= string.Empty;

        if (input is bool boolValue)
        {
            return Task.FromResult(Result<object?>.Succeeded(boolValue ? trueLabel : falseLabel));
        }

        if (input is not null
            && bool.TryParse(input.ToString() ?? string.Empty, out var parsed))
        {
            return Task.FromResult(Result<object?>.Succeeded(parsed ? trueLabel : falseLabel));
        }

        return Task.FromResult(Result<object?>.Succeeded(falseLabel));
    }
}
