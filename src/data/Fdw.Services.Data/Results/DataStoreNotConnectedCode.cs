using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Data.Results;

/// <summary>
/// A data store was asked to be read, written or built while it is abstract: it states its paths, containers and fields and has no connection yet (FDW-8723).
/// </summary>
/// <remarks>
/// An abstract data store is planned before it exists: it lists and shows in the plan, and becomes real in place when it is given a connection. Refused
/// rather than served, because an empty answer would read as a store with nothing in it. HTTP 400.
/// </remarks>
[TypeOption(typeof(DataServiceResultCodes), "DataStoreNotConnected", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DataStoreNotConnectedCode : DataServiceResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DataStoreNotConnectedCode"/> class.</summary>
    public DataStoreNotConnectedCode()
        : base(21451, "DataStoreNotConnected",
            ResultSeverities.ByName("Error"),
            "Data store '{dataStore}' is abstract: it has no connection yet, so nothing can be read from it or written to it; give it a connection to make it real",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller which of their data stores is abstract.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
