using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions;

namespace Fdw.Data.Transformations;

/// <summary>
/// Returns a literal constant value, ignoring the input.
/// </summary>
[TypeOption(typeof(TransformationTypes), "Constant")]
public sealed class ConstantFieldTransformer : FieldTransformationBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConstantFieldTransformer"/> class.
    /// </summary>
    public ConstantFieldTransformer()
        : base(
            name: "Constant",
            displayName: "Constant",
            description: "Returns a literal constant value, ignoring the input.",
            category: "Injection",
            supportsBatching: true,
            new OperationParameterDefinition
            {
                Name = "value",
                Kind = "Scalar",
                IsRequired = true,
                DisplayName = "Value",
                HelpText = "The constant value to return."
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
        context.Parameters.TryGetValue("value", out var value);

        return Task.FromResult(value is null ? Result<object?>.NoValue() : Result<object?>.Succeeded(value));
    }
}
