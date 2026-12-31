using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>
/// The placement of a host that registers none: it places nothing and refuses every member it is asked to place (FDW-3692).
/// </summary>
/// <remarks>
/// A provider that declares its members are placed cannot make one that sits nowhere. A host that never wired a placement in therefore
/// starts, reads and runs as before, and fails the first create with a message that names what is missing, in the same way a host with no
/// workspace permissions service refuses to create a workspace. It never places the member somewhere it guessed.
/// </remarks>
public sealed class UnavailablePlacement : IConfigurationPlacement
{
    private readonly ILogger<UnavailablePlacement> _logger;

    /// <summary>Initializes a new instance of the <see cref="UnavailablePlacement"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public UnavailablePlacement(ILogger<UnavailablePlacement>? logger = null)
    {
        _logger = logger ?? NullLogger<UnavailablePlacement>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodes(61095)]
    public Task<Result> Place(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<Result>(Failure.From(DefaultConfigurationProviderLog<UnavailablePlacement>.PlacementUnavailable(_logger, request.Kind, request.Name)));
    }

    /// <inheritdoc/>
    /// <remarks>Answers success, so the delete goes ahead as it did before FDW-8470: a host that registers no placement places nothing (<see cref="Place"/> refuses), so it keeps no workspace link of its own to take away. Logged at Trace. A link another host wrote, on a store two hosts share, stays current; the FDW-8470 operator script retires it.</remarks>
    [ReturnsResultCodes]
    public Task<Result> Unplace(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        DefaultConfigurationProviderLog<UnavailablePlacement>.UnplacementNotKept(_logger, request.Kind, request.Name);
        return Task.FromResult(Result.Succeeded());
    }

    /// <inheritdoc/>
    /// <remarks>A host with no placement has no workspace links to write: a workspace owner is refused as a placement is, never written somewhere it guessed.</remarks>
    [ReturnsResultCodes(61095)]
    public Task<Result> Reown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(DefaultConfigurationProviderLog<UnavailablePlacement>.PlacementUnavailable(_logger, request.Kind, request.Name)));

    /// <inheritdoc/>
    /// <remarks>Answers success, as <see cref="Unplace"/> does: this host keeps no workspace link of the member.</remarks>
    [ReturnsResultCodes]
    public Task<Result> Disown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        DefaultConfigurationProviderLog<UnavailablePlacement>.OwnershipNotKept(_logger, request.Kind, request.Name, workspaceId);
        return Task.FromResult(Result.Succeeded());
    }

    /// <inheritdoc/>
    /// <remarks>A host with no placement has no place to write a stated one in: refused as a placement is, never made with no place.</remarks>
    [ReturnsResultCodes(61095)]
    public Task<Result<Guid>> ResolvePlace(PlacementRequest request, string place, CancellationToken cancellationToken = default)
        => Task.FromResult<Result<Guid>>(Failure.From(DefaultConfigurationProviderLog<UnavailablePlacement>.PlacementUnavailable(_logger, request.Kind, request.Name)));

    /// <inheritdoc/>
    /// <remarks>A host with no placement has no place to write a stated one in: refused as a placement is, never made with no place.</remarks>
    [ReturnsResultCodes(61095)]
    public Task<Result> PlaceIn(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(DefaultConfigurationProviderLog<UnavailablePlacement>.PlacementUnavailable(_logger, request.Kind, request.Name)));

    /// <inheritdoc />
    [ReturnsResultCodes(61095)]
    public Task<Result<bool>> JudgeDefaultPlace(PlacementRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult<Result<bool>>(Failure.From(DefaultConfigurationProviderLog<UnavailablePlacement>.PlacementUnavailable(_logger, request.Kind, request.Name)));

    /// <inheritdoc/>
    [ReturnsResultCodes(91731)]
    public Task<Result<IFilterNode>> InWorkspace(IReadOnlyList<string> kinds, string workspace, CancellationToken cancellationToken = default)
        => Task.FromResult<Result<IFilterNode>>(Failure.From(ConfigurationScopeLog<UnavailablePlacement>.WorkspacesUnavailable(_logger, workspace)));
}
