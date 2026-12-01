using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// A clear list states a member its item cannot clear (FDW-8005): the member is never ignored, and the message lists what the list may hold. Caller-input validation failure: HTTP 400 (Validation category).
/// </summary>
[TypeOption(typeof(DataSetsResultCodes), "ClearMemberNotClearable", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ClearMemberNotClearableCode : DataSetsResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ClearMemberNotClearableCode"/> class.
    /// </summary>
    public ClearMemberNotClearableCode()
        : base(20046, "ClearMemberNotClearable",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' create/update rejected: {part} '{partName}' states '{field}' in clear, which it cannot clear; its clear list may hold: {clearable}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
