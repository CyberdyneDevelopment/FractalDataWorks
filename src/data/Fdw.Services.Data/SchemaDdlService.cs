using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Abstractions;
using Fdw.Results;
using Fdw.Schema.Ddl.Commands;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// Runs DDL on a connection through the connection's type (FDW-3617), as <see cref="SchemaInformationService"/> runs discovery: the
/// connection is found by name, its type is read off its configuration, and a type that offers DDL execution is handed the live connection.
/// </summary>
/// <remarks>
/// Why nothing is assumed: a connection with no configuration, a type that is not registered and a type that offers no DDL execution are
/// each refused by name, before the connection is opened, and no other kind's way of running DDL stands in for one.
/// </remarks>
public sealed class SchemaDdlService : ISchemaDdlService
{
    private readonly IConnectionProvider _connectionProvider;
    private readonly IConnectionConfigurationProvider _configProvider;
    private readonly ILogger<SchemaDdlService> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="SchemaDdlService"/>.
    /// </summary>
    /// <param name="connectionProvider">Opens the connection the DDL runs on.</param>
    /// <param name="configProvider">Reads the connection's configuration.</param>
    /// <param name="logger">The logger.</param>
    public SchemaDdlService(
        IConnectionProvider connectionProvider,
        IConnectionConfigurationProvider configProvider,
        ILogger<SchemaDdlService>? logger = null)
    {
        _connectionProvider = connectionProvider;
        _configProvider = configProvider;
        _logger = logger ?? NullLogger<SchemaDdlService>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Execute(
        string connectionName,
        IReadOnlyList<IDdlCommand> commands,
        CancellationToken cancellationToken = default)
    {
        // A failed read is passed up with its own code; only a connection that is not there answers ConnectionConfigNotFound (FDW-8952).
        var configured = (await _configProvider.Get(connectionName, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false))
            .WhenAbsent(() => Failure.From(SchemaInformationLog<SchemaDdlService>.ConnectionConfigNotFound(_logger, connectionName)));
        if (!configured.HasSucceeded(out var configuredValue))
            return configured.PassUp();

        var connection = configuredValue!;

        var connectionType = ConnectionTypes.ByName(connection.Implementation);
        if (ReferenceEquals(connectionType, ConnectionTypes.NotFound))
            return Failure.From(SchemaInformationLog<SchemaDdlService>.ConnectionTypeUnknown(_logger, connection.Name, connection.Implementation));

        if (connectionType is not IDdlExecution execution)
        {
            return Failure.From(
                ConnectionsResultCodes.ByName("DdlExecutionNotOffered"),
                _logger,
                ResultDetails.Create("connectionType", connection.Implementation));
        }

        var live = await _connectionProvider.Get(connection.Name, cancellationToken).ConfigureAwait(false);
        if (live.IsCancelled)
            return live.WithoutValue();

        if (!live.HasSucceeded(out var liveValue) || liveValue is null)
        {
            return ConnectionFailures.Caused<bool>(
                live.WithoutValue(),
                live.CurrentMessage is { } buildError
                    ? SchemaInformationLog<SchemaDdlService>.ConnectionBuildFailed(_logger, connection.Name, buildError)
                    : SchemaInformationLog<SchemaDdlService>.ConnectionBuildFailedNoDetails(_logger, connection.Name)).WithoutValue();
        }

        return await execution.ExecuteDdl(liveValue, commands, cancellationToken).ConfigureAwait(false);
    }
}
