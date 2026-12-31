using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.DataStores;

/// <summary>
/// The builder of an abstract data store (FDW-8723). It builds nothing: an abstract store has no connection to read through, so configuring it answers
/// <c>DataStoreNotConnected</c>, and every read or write that builds a store is refused by name before a connection is looked up.
/// </summary>
internal sealed class AbstractDataStoreBuilder : IDataStoreBuilder
{
    private readonly ILogger _logger;
    private string? _name;

    /// <summary>Initializes a new instance of the <see cref="AbstractDataStoreBuilder"/> class.</summary>
    /// <param name="logger">The logger.</param>
    internal AbstractDataStoreBuilder(ILogger? logger) => _logger = logger ?? NullLogger.Instance;

    /// <inheritdoc />
    [ReturnsResultCodes(21451)]
    public Result Configure(IGenericConfiguration storeConfig)
    {
        if (storeConfig is IDataStoreImplementationConfiguration store)
            _name = store.Name;

        return NotConnected();
    }

    /// <inheritdoc />
    public void DeclareByHost()
    {
    }

    /// <inheritdoc />
    public void DeclareSlice(IReadOnlyCollection<string> containerNames)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21451, 91010)]
    public Task<Result<IDataStore>> Build(CancellationToken cancellationToken = default)
        => Task.FromResult(NotConnected().PassUp<IDataStore>());

    [ReturnsResultCodes(21451)]
    private Result NotConnected()
        => Failure.From(DataServiceResultCodes.ByName("DataStoreNotConnected"), _logger, ResultDetails.Create("dataStore", _name ?? string.Empty));
}
