using System;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Conventions;

namespace Fdw.Services.Data;

/// <summary>
/// Resolves the per-transport <see cref="IDataStoreBuilder"/> for a store configuration via the
/// registered <see cref="DataStoreTypes"/> TypeCollection.
/// </summary>
/// <remarks>
/// Why: <see cref="ConfiguredDataStoreProvider"/> (the pure, connection-agnostic core that lives in
/// <c>Fdw.Data.DataNodes</c>) cannot reference <see cref="DataStoreTypes"/> directly — that
/// TypeCollection lives alongside the connection/service-type packages the core deliberately excludes
/// (see the "Why" remarks on <see cref="IDataStoreBuilderSelector"/>). This is the concrete,
/// connection-aware selector that <see cref="ConfigurationGatewayDataStoreProvider.Register"/> registers
/// so the core provider can dispatch to a transport builder without knowing which transports exist.
/// </remarks>
public sealed class DataStoreTypesBuilderSelector : IDataStoreBuilderSelector
{
    /// <inheritdoc/>
    [ReturnsResultCodes(61017)]
    public Result<IDataStoreBuilder> Select(IDataStoreImplementationConfiguration configuration, ILogger? logger = null)
    {
        var option = DataStoreTypes.ByName(configuration.Implementation);
        if (option == DataStoreTypes.NotFound)
        {
            return Failure.From(DataStoreProviderLog<DataStoreTypesBuilderSelector>.NoDataStoreTypeFoundAtStartup(
                    (logger ?? NullLogger.Instance).ForOwner<DataStoreTypesBuilderSelector>(),
                    configuration.Implementation ?? LogPlaceholders.Null,
                    configuration.Name));
        }

        return Result<IDataStoreBuilder>.Succeeded(option.SupplyBuilder(logger));
    }
}
