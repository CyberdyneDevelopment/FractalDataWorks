using System;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions;

namespace Fdw.Data.Transformations;

/// <summary>
/// Returns a named runtime value from the transform context, ignoring the input.
/// Supports "operatingDate" and "now" parameter names.
/// </summary>
[TypeOption(typeof(TransformationTypes), "Parameter")]
public sealed class ParameterFieldTransformer : FieldTransformationBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ParameterFieldTransformer"/> class.
    /// </summary>
    public ParameterFieldTransformer()
        : base(
            name: "Parameter",
            displayName: "Parameter",
            description: "Returns a named runtime value from the transform context, ignoring the input.",
            category: "Injection",
            supportsBatching: true,
            new OperationParameterDefinition
            {
                Name = "name",
                Kind = "Scalar",
                IsRequired = true,
                DisplayName = "Parameter Name",
                HelpText = "The name of the runtime parameter to return (e.g., 'operatingDate', 'now')."
            })
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(61007, 61008)]
    public override Task<Result<object?>> Transform(
        object? input,
        TransformationContext context,
        CancellationToken cancellationToken = default)
    {
        if (!context.Parameters.TryGetValue("name", out var name) || string.IsNullOrWhiteSpace(name))
        {
            return Task.FromResult<Result<object?>>(Failure.From(FieldTransformerLog<ParameterFieldTransformer>.ParameterNameMissing(NullLogger<ParameterFieldTransformer>.Instance)));
        }

        if (string.Equals(name, "operatingDate", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(Result<object?>.Succeeded((object)context.OperatingDate));
        }

        if (string.Equals(name, "now", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(Result<object?>.Succeeded((object)context.ExecutionTimestamp));
        }

        return Task.FromResult<Result<object?>>(Failure.From(FieldTransformerLog<ParameterFieldTransformer>.ParameterNameUnknown(NullLogger<ParameterFieldTransformer>.Instance, name)));
    }
}
