using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>Finds the mover a package registered for a kind (FDW-8982).</summary>
/// <remarks>Never a name switch: the movers are the ones the container holds, and a kind with none, or two, is a failure that says so.</remarks>
public sealed class WorkspaceResourceMovers : IWorkspaceResourceMovers
{
    private readonly IReadOnlyList<IWorkspaceResourceMover> _movers;
    private readonly ILogger<WorkspaceResourceMovers> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceResourceMovers"/> class.</summary>
    /// <param name="movers">Every mover registered on this host.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceResourceMovers(IEnumerable<IWorkspaceResourceMover> movers, ILogger<WorkspaceResourceMovers>? logger = null)
    {
        _movers = [.. movers];
        _logger = logger ?? NullLogger<WorkspaceResourceMovers>.Instance;
    }

    /// <inheritdoc />
    public IGenericResult<IWorkspaceResourceMover> Find(IWorkspaceResourceKind kind)
    {
        var ofKind = _movers.Where(mover => ReferenceEquals(mover.Kind, kind)).ToList();
        if (ofKind.Count == 1)
            return GenericResult<IWorkspaceResourceMover>.Success(ofKind[0]);

        return GenericResult<IWorkspaceResourceMover>.Failure(
            WorkspacesResultCodes.ByName("PromotionKindHasNoMover"), _logger,
            ResultDetails.Create("kind", kind.Name, "reason", ofKind.Count == 0 ? "no package registered a mover for it" : "more than one package registered a mover for it"));
    }
}
