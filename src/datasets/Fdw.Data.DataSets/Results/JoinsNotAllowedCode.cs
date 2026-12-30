using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// Joins, or a statement of how the sources combine, on a data set of one source: only a data set of several sources, Compound or Federated, has them (FDW-1031, FDW-6807). Caller-input validation failure: HTTP 400 (Validation category).
/// </summary>
[TypeOption(typeof(DataSetsResultCodes), "JoinsNotAllowed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class JoinsNotAllowedCode : DataSetsResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="JoinsNotAllowedCode"/> class.
    /// </summary>
    public JoinsNotAllowedCode()
        : base(20013, "JoinsNotAllowed",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' create/update rejected: it has one source, so it takes no joins and no sourceCombination",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
