using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// The gate of a host where no package registered a decision (FDW-8121): a change that releases nothing decided, or gives standing in a workspace
/// that owns nothing decided, is made; any other is refused, because who may make it cannot be told.
/// </summary>
public sealed class UndecidedWorkspaceOwnedItemGate : IWorkspaceOwnedItemGate
{
    private readonly ILogger<UndecidedWorkspaceOwnedItemGate> _logger;

    /// <summary>Initializes a new instance of the <see cref="UndecidedWorkspaceOwnedItemGate"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public UndecidedWorkspaceOwnedItemGate(ILogger<UndecidedWorkspaceOwnedItemGate>? logger = null) =>
        _logger = logger ?? NullLogger<UndecidedWorkspaceOwnedItemGate>.Instance;

    /// <inheritdoc />
    public async Task<IGenericResult> Release(
        IWorkspaceImplementationConfiguration workspace, IReadOnlyList<WorkspaceResourceConfiguration> released,
        Func<CancellationToken, Task<IGenericResult>> change, CancellationToken cancellationToken = default)
    {
        var decided = WorkspaceOwnedItems.Decided(workspace.Name, released, _logger);
        if (!decided.IsSuccess || decided.Value is null) return decided;

        return decided.Value.Count == 0
            ? await change(cancellationToken).ConfigureAwait(false)
            : GenericResult.Failure(WorkspaceOwnedItemGateLog.NoDecisionRegistered(_logger, workspace.Name, decided.Value.Count));
    }

    /// <inheritdoc />
    public Task<IGenericResult> Admit(
        IWorkspaceImplementationConfiguration workspace, WorkspaceStandingGrant grant,
        Func<CancellationToken, Task<IGenericResult>> change, CancellationToken cancellationToken = default) =>
        Release(workspace, [.. workspace.Resources], change, cancellationToken);
}
