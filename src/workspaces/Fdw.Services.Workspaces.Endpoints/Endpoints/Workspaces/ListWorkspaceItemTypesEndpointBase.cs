using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Lists the types of item a workspace of this server may hold: those of every package the server has.</summary>
/// <remarks>Everyone signed in may ask; it names types, never items. A type that is part of another is left out, because it goes where the other goes.</remarks>
public abstract class ListWorkspaceItemTypesEndpointBase : CrudListEndpointBase<WorkspaceItemTypeDto>
{
    /// <summary>Initializes a new instance of the <see cref="ListWorkspaceItemTypesEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    protected ListWorkspaceItemTypesEndpointBase(ILogger<ListWorkspaceItemTypesEndpointBase> logger) : base(logger)
    {
    }

    /// <inheritdoc />
    protected override string ResourceName => "workspace-item-types";

    /// <inheritdoc />
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    /// <remarks>Off: the types come from the packages the server has, not from a container.</remarks>
    protected override bool ETagEnabled => false;

    /// <inheritdoc />
    protected override string EndpointSummary => "List the types of item a workspace may hold";

    /// <inheritdoc />
    protected override string EndpointDescription => "Returns every type of item this server's packages let a workspace hold.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<List<WorkspaceItemTypeDto>>> LoadItems(CancellationToken ct)
        => Task.FromResult<Result<List<WorkspaceItemTypeDto>>>(Result<List<WorkspaceItemTypeDto>>.Succeeded(
            [.. WorkspaceItemTypes.All()
                .Where(itemType => itemType.Listing.PartOf is null)
                .OrderBy(itemType => itemType.Name, StringComparer.Ordinal)
                .Select(itemType => new WorkspaceItemTypeDto
                {
                    Name = itemType.Name,
                    CanBeOwned = itemType.CanBeOwned,
                    CanBePromoted = itemType.CanBePromoted,
                    IsAttached = !itemType.Listing.ReadByOwnSource,
                    IsForMembersOnly = itemType.IsForMembersOnly,
                })]));
}
