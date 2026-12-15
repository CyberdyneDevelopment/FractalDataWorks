using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Data.Results;

/// <summary>
/// A data store that already has a connection was asked to be connected (FDW-8723): only an abstract data store is connected, once. A real store changes
/// its connection through its update. HTTP 409.
/// </summary>
[TypeOption(typeof(DataServiceResultCodes), "DataStoreAlreadyConnected", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DataStoreAlreadyConnectedCode : DataServiceResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DataStoreAlreadyConnectedCode"/> class.</summary>
    public DataStoreAlreadyConnectedCode()
        : base(41450, "DataStoreAlreadyConnected",
            ResultSeverities.ByName("Error"),
            "Data store '{dataStore}' already has a connection; only an abstract data store is connected, and a real one changes its connection through its update",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller which of their data stores is already real.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
