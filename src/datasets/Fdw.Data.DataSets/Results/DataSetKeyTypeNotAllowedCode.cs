using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// A data set key states no key type, or one a data set key may not have (FDW-8042): the type is the caller's choice and none is assumed. The
/// message lists the types that are allowed. Caller-input validation failure: HTTP 400 (Validation category).
/// </summary>
[TypeOption(typeof(DataSetsResultCodes), "DataSetKeyTypeNotAllowed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DataSetKeyTypeNotAllowedCode : DataSetsResultCodeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DataSetKeyTypeNotAllowedCode"/> class.
    /// </summary>
    public DataSetKeyTypeNotAllowedCode()
        : base(20048, "DataSetKeyTypeNotAllowed",
            ResultSeverities.ByName("Error"),
            "DataSet '{name}' create/update rejected: key '{keyName}' must state a key type a data set key may have (stated: '{keyType}'); it may be one of: {allowed}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
