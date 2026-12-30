using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// A run that ended with a cancelled result (FDW-6065): a cancel is not a failure and not a refusal, so a failure threshold does not count it and its words say
/// neither.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(RunFailureKinds), "Cancelled")]
public sealed class CancelledRunFailureKind : RunFailureKindBase
{
    /// <summary>Initializes a new instance of the <see cref="CancelledRunFailureKind"/> class.</summary>
    public CancelledRunFailureKind()
        : base("Cancelled", false, false, false)
    {
    }

    /// <inheritdoc />
    public override string Describe(RunFailureClassification failure) => "The run was cancelled; a cancel is not a failure, and a failure threshold does not count it";
}
