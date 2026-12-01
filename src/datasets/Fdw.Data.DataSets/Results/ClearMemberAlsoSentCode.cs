using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// A member is both sent and stated in the clear list of its item (FDW-8005): which of the two was meant is never guessed. Caller-input validation failure: HTTP 400 (Validation category).
/// </summary>
[TypeOption(typeof(DataSetsResultCodes), "ClearMemberAlsoSent", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ClearMemberAlsoSentCode : DataSetsResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ClearMemberAlsoSentCode"/> class.
    /// </summary>
    public ClearMemberAlsoSentCode()
        : base(20047, "ClearMemberAlsoSent",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' create/update rejected: {part} '{partName}' both sends '{field}' and states it in clear; do one",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
