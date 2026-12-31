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
/// Trims whitespace or specified characters from a string field value.
/// </summary>
[TypeOption(typeof(TransformationTypes), "Trim")]
public sealed class TrimFieldTransformer : FieldTransformationBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TrimFieldTransformer"/> class.
    /// </summary>
    public TrimFieldTransformer()
        : base(
            name: "Trim",
            displayName: "Trim",
            description: "Trims whitespace or specified characters from both ends of a string value.",
            category: "String",
            supportsBatching: true,
            new OperationParameterDefinition
            {
                Name = "chars",
                Kind = "Scalar",
                IsRequired = false,
                DisplayName = "Characters",
                HelpText = "Specific characters to trim. Defaults to whitespace if not specified."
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
        if (input is null)
        {
            return Task.FromResult(Result<object?>.NoValue());
        }

        var value = input.ToString() ?? string.Empty;

        if (context.Parameters.TryGetValue("chars", out var chars) && !string.IsNullOrEmpty(chars))
        {
            return Task.FromResult(((object?)value.Trim(chars.ToCharArray())) is { } found ? Result<object?>.Succeeded(found) : Result<object?>.NoValue());
        }

        return Task.FromResult(((object?)value.Trim()) is { } found2 ? Result<object?>.Succeeded(found2) : Result<object?>.NoValue());
    }
}
