using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Connections.Tests;

/// <summary>A stand-in for the check of connections: a connection serves no purpose and holds no rows of the platform until a test says so.</summary>
internal sealed class PurposeGateDouble : IConnectionPurposeGate, IConnectionNameGate
{
    private readonly HashSet<string> _purposed = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<Guid> _platform = [];

    public PurposeGateDouble Serving(string connectionName)
    {
        _purposed.Add(connectionName);
        return this;
    }

    public PurposeGateDouble HoldingPlatformRows(Guid connectionId)
    {
        _platform.Add(connectionId);
        return this;
    }

    public Task<Result<bool>> HoldsPlatformRows(Guid connectionId, CancellationToken cancellationToken = default)
        => Task.FromResult<Result<bool>>(Result<bool>.Succeeded(_platform.Contains(connectionId)));

    public Task<Result> AdmitOwnData(Guid connectionId, Guid? dataStoreId = null, CancellationToken cancellationToken = default)
        => Task.FromResult(_platform.Contains(connectionId)
            ? Failure.From(new GenericMessage($"'{connectionId}' holds the platform's rows"))
            : Result.Succeeded());

    public Task<Result<IReadOnlyList<IConnectionImplementationConfiguration>>> PlatformConnections(CancellationToken cancellationToken = default)
        => Task.FromResult<Result<IReadOnlyList<IConnectionImplementationConfiguration>>>(Result<IReadOnlyList<IConnectionImplementationConfiguration>>.Succeeded([]));

    public Result Declared() => Result.Succeeded();

    public Task<Result> Admit(string connectionName, CancellationToken cancellationToken = default)
        => Task.FromResult(_purposed.Contains(connectionName)
            ? Failure.From(new GenericMessage($"'{connectionName}' serves a purpose"))
            : Result.Succeeded());

    public Task<Result> Admit(Guid connectionId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The connection provider asks by name.");

    public Task<Result> AdmitName(string connectionName, CancellationToken cancellationToken = default)
        => Admit(connectionName, cancellationToken);

    public Task<Result> AdmitRename(string connectionName, string newName, CancellationToken cancellationToken = default)
        => Admit(connectionName, cancellationToken);
}
