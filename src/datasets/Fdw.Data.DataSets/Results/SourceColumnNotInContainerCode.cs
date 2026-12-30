using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// A source of a data set maps a field to a column its container does not have (FDW-8596): no read can fill the field, so the save is refused, naming
/// the source, the column and the container. Caller-input validation failure: HTTP 400 (Validation category).
/// </summary>
[TypeOption(typeof(DataSetsResultCodes), "SourceColumnNotInContainer", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class SourceColumnNotInContainerCode : DataSetsResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SourceColumnNotInContainerCode"/> class.
    /// </summary>
    public SourceColumnNotInContainerCode()
        : base(20049, "SourceColumnNotInContainer",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' source '{source}' reads column '{column}' for field '{field}', which container '{container}' of data store '{dataStore}' does not have",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
