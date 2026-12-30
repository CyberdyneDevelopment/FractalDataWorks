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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Release(
        IWorkspaceImplementationConfiguration workspace, IReadOnlyList<WorkspaceResourceConfiguration> released,
        Func<CancellationToken, Task<Result>> change, CancellationToken cancellationToken = default)
    {
        var decided = WorkspaceOwnedItems.Decided(workspace.Name, released, _logger);
        if (!decided.HasSucceeded(out var decidedValue) || decidedValue is null) return decided.PassUp();

        return decidedValue.Count == 0
            ? await change(cancellationToken).ConfigureAwait(false)
            : Failure.From(WorkspaceOwnedItemGateLog<UndecidedWorkspaceOwnedItemGate>.NoDecisionRegistered(_logger, workspace.Name, decidedValue.Count));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Admit(
        IWorkspaceImplementationConfiguration workspace, WorkspaceStandingGrant grant,
        Func<CancellationToken, Task<Result>> change, CancellationToken cancellationToken = default) =>
        Release(workspace, [.. workspace.Resources], change, cancellationToken);
}
