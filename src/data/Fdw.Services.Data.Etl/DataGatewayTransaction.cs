using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Etl;

/// <summary>
/// Default implementation of <see cref="IDataGatewayTransaction"/>.
/// Wraps an <see cref="IDataConnectionTransaction"/> opened by a transactional connection.
/// Container resolution uses the same DataStore tree path as <see cref="EtlDataGateway"/>.
/// </summary>
internal sealed class DataGatewayTransaction : IDataGatewayTransaction
{
    private readonly IDataConnectionTransaction _connectionTransaction;
    private readonly string _connectionName;
    private readonly Func<IDataCommand, DataStoreTarget, CancellationToken, Task<Result<IDataContainer>>> _resolveContainer;
    private readonly ILogger<EtlDataGateway> _logger;
    private bool _disposed;

    internal DataGatewayTransaction(
        IDataConnectionTransaction connectionTransaction,
        string connectionName,
        Func<IDataCommand, DataStoreTarget, CancellationToken, Task<Result<IDataContainer>>> resolveContainer,
        ILogger<EtlDataGateway> logger)
    {
        _connectionTransaction = connectionTransaction;
        _connectionName = connectionName;
        _resolveContainer = resolveContainer;
        _logger = logger;
    }

    /// <inheritdoc />
    public bool IsActive => !_disposed && _connectionTransaction.IsActive;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<T>> Execute<T>(
        IDataCommand command,
        DataStoreTarget target,
        CancellationToken cancellationToken = default)
    {
        if (_disposed)
            return Failure.From(DataGatewayLogger<EtlDataGateway>.TransactionEnded(_logger, _connectionName, command.CommandType));

        if (!string.Equals(target.DataStore, _connectionName, StringComparison.OrdinalIgnoreCase))
        {
            return Failure.From(DataGatewayLogger<EtlDataGateway>.TransactionConnectionMismatch(_logger, _connectionName, target.DataStore));
        }

        var containerResult = await _resolveContainer(command, target, cancellationToken).ConfigureAwait(false);
        if (!containerResult.HasSucceeded(out var container))
            return containerResult.PassUp<T>();
        if (container is null)
        {
            return Failure.From(DataGatewayLogger<EtlDataGateway>.TransactionContainerNotDeclared(_logger, _connectionName, target.Container));
        }

        // A list read that finds nothing answers an empty list, never a None, inside a unit as outside one (FDW-8934).
        return (await _connectionTransaction.Execute<T>(command, container, cancellationToken)
            .ConfigureAwait(false)).EmptyWhenNone();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Execute(
        IDataCommand command,
        DataStoreTarget target,
        CancellationToken cancellationToken = default)
    {
        var result = await Execute<object>(command, target, cancellationToken).ConfigureAwait(false);
        return result.WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(40000, 49999)]
    [ReturnsResultCodeRange(70000, 99999)]
    [ReturnsResultCodeRange(110000, 119999)]
    public Task<Result> Commit(CancellationToken cancellationToken = default)
        => _connectionTransaction.Commit(cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(40000, 49999)]
    [ReturnsResultCodeRange(70000, 79999)]
    [ReturnsResultCodeRange(90000, 99999)]
    [ReturnsResultCodeRange(110000, 119999)]
    public Task<Result> Rollback(CancellationToken cancellationToken = default)
        => _connectionTransaction.Rollback(cancellationToken);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;
        await _connectionTransaction.DisposeAsync().ConfigureAwait(false);
    }
}
