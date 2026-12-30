using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;
using Fdw.Data.Transformations;
using Fdw.Results;

namespace Fdw.Data.DataSets.Tests;

/// <summary>
/// A transformation that always answers a cancel: no transformation of the platform does, so the mapper's handling of one is tested with an option of this test assembly.
/// </summary>
[TypeOption(typeof(TransformationTypes), OptionName)]
public sealed class CancelledFieldTransformer : FieldTransformationBase
{
    /// <summary>The option a field mapping selects this transformation by.</summary>
    public const string OptionName = "CancelledProbe";

    /// <summary>Initializes a new instance of the <see cref="CancelledFieldTransformer"/> class.</summary>
    public CancelledFieldTransformer()
        : base(
            name: OptionName,
            displayName: "Cancelled probe",
            description: "Answers a cancel for every value.",
            category: "Test",
            supportsBatching: false)
    {
    }

    /// <inheritdoc/>
    public override Task<Result<object?>> Transform(object? input, TransformationContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<object?>());
}
