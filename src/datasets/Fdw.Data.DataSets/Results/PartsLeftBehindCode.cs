using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// A change leaves behind what the data set it makes cannot keep (FDW-6807): joins, a statement of how the sources combine, a federation
/// strategy or option values, aggregates, or a mapped field the change leaves with no mapping. Nothing is dropped, and the message lists every such part
/// and how it is removed. Caller-input validation failure: HTTP 400 (Validation category).
/// </summary>
[TypeOption(typeof(DataSetsResultCodes), "PartsLeftBehind", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PartsLeftBehindCode : DataSetsResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PartsLeftBehindCode"/> class.
    /// </summary>
    public PartsLeftBehindCode()
        : base(20042, "PartsLeftBehind",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' update rejected: it leaves behind what the {implementation} data set it makes cannot keep. {found}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
