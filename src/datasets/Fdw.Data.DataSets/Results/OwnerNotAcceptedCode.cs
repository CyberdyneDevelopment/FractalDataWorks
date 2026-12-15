using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// An update stated an owner for a data set whose kind keeps its owner in columns of its own (a variation), so the request cannot set it (FDW-8785).
/// Caller-input validation failure: HTTP 400 (Validation category).
/// </summary>
/// <remarks>The owner of a variation is set through the variation's own routes; ignoring the stated owner would answer success and change nothing, so the update is refused.</remarks>
[TypeOption(typeof(DataSetsResultCodes), "OwnerNotAccepted", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class OwnerNotAcceptedCode : DataSetsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="OwnerNotAcceptedCode"/> class.</summary>
    public OwnerNotAcceptedCode()
        : base(20051, "OwnerNotAccepted",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' update rejected: it is a '{implementation}' data set, whose owner this request does not set",
            isRetryable: false)
    {
    }
}
