using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Connections.Tests;

/// <summary>A stand-in for the purposes of connections: a connection serves none until a test says so.</summary>
internal sealed class PurposeGateDouble : IConnectionPurposeGate
{
    private readonly HashSet<string> _purposed = new(StringComparer.OrdinalIgnoreCase);

    public PurposeGateDouble Serving(string connectionName)
    {
        _purposed.Add(connectionName);
        return this;
    }

    public IGenericResult Declared() => GenericResult.Success();

    public Task<IGenericResult> Admit(string connectionName, CancellationToken cancellationToken = default)
        => Task.FromResult(_purposed.Contains(connectionName)
            ? GenericResult.Failure(new GenericMessage($"'{connectionName}' serves a purpose"))
            : GenericResult.Success());

    public Task<IGenericResult> Admit(Guid connectionId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The connection provider asks by name.");

    public Task<IGenericResult> AdmitRename(string connectionName, string newName, CancellationToken cancellationToken = default)
        => Admit(connectionName, cancellationToken);
}
