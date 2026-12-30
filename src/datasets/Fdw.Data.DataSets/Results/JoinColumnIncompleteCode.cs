using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// A column pair of a Compound or Federated data set's join leaves a side blank (FDW-6808). Refused when the data set is saved and before it
/// is read. Caller-input validation failure: HTTP 400 (Validation category).
/// </summary>
[TypeOption(typeof(DataSetsResultCodes), "JoinColumnIncomplete", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class JoinColumnIncompleteCode : DataSetsResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="JoinColumnIncompleteCode"/> class.
    /// </summary>
    public JoinColumnIncompleteCode()
        : base(20045, "JoinColumnIncomplete",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' join {ordinal} column pair {pair} states no {field}; each pair states a field of the left source and a field of the right source",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
