using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// A Compound or Federated data set's join matches on a condition and states no pair of columns (FDW-6808). No pair is assumed: refused when
/// the data set is saved and before it is read. Caller-input validation failure: HTTP 400 (Validation category).
/// </summary>
[TypeOption(typeof(DataSetsResultCodes), "JoinColumnsMissing", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class JoinColumnsMissingCode : DataSetsResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="JoinColumnsMissingCode"/> class.
    /// </summary>
    public JoinColumnsMissingCode()
        : base(20043, "JoinColumnsMissing",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' join {ordinal} is a {joinType} join and states no column pair; state at least one pair of columns",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
