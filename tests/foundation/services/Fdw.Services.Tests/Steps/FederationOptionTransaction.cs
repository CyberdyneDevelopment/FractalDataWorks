using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// The unit of work over <see cref="FederationOptionGateway"/>: every write goes to the rows the gateway holds, and whether the unit was committed or
/// rolled back is kept for the steps. A rolled-back unit does not undo the rows: a scenario that sees a failed save asserts the failure, not the rows.
/// </summary>
internal sealed class FederationOptionTransaction : IDataGatewayTransaction
{
    private readonly FederationOptionGateway _gateway;

    internal FederationOptionTransaction(FederationOptionGateway gateway) => _gateway = gateway;

    /// <summary>Gets a value indicating whether the unit was committed.</summary>
    internal bool Committed { get; private set; }

    /// <summary>Gets a value indicating whether the unit was rolled back.</summary>
    internal bool RolledBack { get; private set; }

    /// <inheritdoc/>
    public bool IsActive => !Committed && !RolledBack;

    /// <inheritdoc/>
    public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => _gateway.Execute<T>(command, target, cancellationToken);

    /// <inheritdoc/>
    public Task<IGenericResult> Execute(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => _gateway.Execute(command, target, cancellationToken);

    /// <inheritdoc/>
    public Task<IGenericResult> Commit(CancellationToken cancellationToken = default)
    {
        Committed = true;
        return Task.FromResult(GenericResult.Success());
    }

    /// <inheritdoc/>
    public Task<IGenericResult> Rollback(CancellationToken cancellationToken = default)
    {
        RolledBack = true;
        return Task.FromResult(GenericResult.Success());
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
