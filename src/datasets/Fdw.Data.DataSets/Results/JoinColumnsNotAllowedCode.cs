using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// A Compound or Federated data set's join of every row with every row states pairs of columns, which it does not match on (FDW-6808).
/// Refused when the data set is saved and before it is read. Caller-input validation failure: HTTP 400 (Validation category).
/// </summary>
[TypeOption(typeof(DataSetsResultCodes), "JoinColumnsNotAllowed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class JoinColumnsNotAllowedCode : DataSetsResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="JoinColumnsNotAllowedCode"/> class.
    /// </summary>
    public JoinColumnsNotAllowedCode()
        : base(20044, "JoinColumnsNotAllowed",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' join {ordinal} is a {joinType} join, which matches no columns, and states column pairs; remove them or state a join type that matches columns",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
