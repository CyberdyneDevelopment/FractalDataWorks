using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Workspaces;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

// The real placement, except that a thing whose write states no place gets none: the store of these tests holds no organization to name a default workspace.
internal sealed class NothingPlacedByDefault(DefaultWorkspacePlacement placement) : IConfigurationPlacement
{
    public Task<Result> Place(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Result.Succeeded());

    public Task<Result> Unplace(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => placement.Unplace(request, unit, cancellationToken);

    public Task<Result<bool>> JudgeDefaultPlace(PlacementRequest request, CancellationToken cancellationToken = default)
        => placement.JudgeDefaultPlace(request, cancellationToken);

    public Task<Result> Reown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => placement.Reown(request, workspaceId, unit, cancellationToken);

    public Task<Result> Disown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => placement.Disown(request, workspaceId, unit, cancellationToken);

    public Task<Result<Guid>> ResolvePlace(PlacementRequest request, string place, CancellationToken cancellationToken = default)
        => placement.ResolvePlace(request, place, cancellationToken);

    public Task<Result> PlaceIn(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => placement.PlaceIn(request, workspaceId, unit, cancellationToken);

    public Task<Result<IFilterNode>> InWorkspace(IReadOnlyList<string> kinds, string workspace, CancellationToken cancellationToken = default)
        => placement.InWorkspace(kinds, workspace, cancellationToken);
}
