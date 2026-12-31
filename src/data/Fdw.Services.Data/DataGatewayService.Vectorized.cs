using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// The DataGateway's vectorized entry (FDW-1354): a vectorized command runs only on a store whose connection is
/// vectorized, under that connection's limits, and is never cached.
/// </summary>
public sealed partial class DataGatewayService
{
    /// <inheritdoc/>
    /// <remarks>
    /// A target in a store the host declared is not run here, as for a data command: a non-system caller is refused, and
    /// the system context is sent to the store's configuration gateway (FDW-1068).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<T>> Execute<T>(IVectorizedDataCommand<T> command, DataStoreTarget target, CancellationToken cancellationToken = default)
    {
        var hostDeclared = await IsHostDeclared(target.DataStore, cancellationToken).ConfigureAwait(false);
        if (!hostDeclared.HasSucceeded(out var hostDeclaredValue))
            return hostDeclared.PassUp<T>();

        if (hostDeclaredValue)
        {
            var gateway = HostStoreGateway(target.DataStore, target.Container);
            if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } hostGateway)
                return gateway.PassUp<T>();

            return await hostGateway.Execute(command, target, cancellationToken).ConfigureAwait(false);
        }

        return await ExecuteAdmitted(command, target.DataStore, ct => ExecuteVectorized(command, target, ct), cancellationToken).ConfigureAwait(false);
    }

    // As BeginTransaction checks for ITransactionalDataConnection: the store's connection either holds vectors or the
    // command is refused, naming the store.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<T>> ExecuteVectorized<T>(IVectorizedDataCommand<T> command, DataStoreTarget target, CancellationToken cancellationToken)
    {
        var resolved = await ResolveTargetConnection(command, target, cancellationToken).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue))
            return resolved.PassUp<T>();

        var (container, connection, connectionId) = resolvedValue;
        if (connection is not IVectorizedDataConnection vectorized)
            return Failure.From(DataGatewayLogger<DataGatewayService>.VectorizedNotSupported(_logger, target.DataStore, command.CommandType));

        return await RunOnContainer(command, target, connectionId, ct => vectorized.Execute(command, container, ct), cancellationToken).ConfigureAwait(false);
    }
}
