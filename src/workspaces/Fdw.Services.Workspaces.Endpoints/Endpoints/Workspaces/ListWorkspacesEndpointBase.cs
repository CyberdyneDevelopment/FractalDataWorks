using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;
using System;
using Fdw.Services.Abstractions;
using Fdw.Web.RestEndpoints.Models;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>
/// Lists the workspaces visible to the caller, one page at a time (FDW-951). <c>?q=</c> finds a workspace by its name and its description (FDW-8146).
/// </summary>
public abstract class ListWorkspacesEndpointBase : CrudPageEndpointBase<IWorkspaceImplementationConfiguration, WorkspaceSummaryResponse>
{
    private readonly IWorkspaceConfigurationProvider _provider;
    private readonly IWorkspaceAccessPolicy _access;

    /// <summary>Initializes a new instance of the <see cref="ListWorkspacesEndpointBase"/> class.</summary>
    protected ListWorkspacesEndpointBase(ILogger<ListWorkspacesEndpointBase> logger, IWorkspaceConfigurationProvider provider, IWorkspaceAccessPolicy access) : base(logger)
    {
        _provider = provider;
        _access = access;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "workspaces";

    /// <inheritdoc />
    /// <remarks>
    /// Everyone signed in may ask; what comes back is decided per workspace by
    /// <see cref="IWorkspaceAccessPolicy.MayView"/>: a workspace is listed for exactly the callers who
    /// may view it (FDW-937) -- every one for a holder of <c>workspaces:read</c>, and otherwise those
    /// the caller owns, is a member of, holds <c>workspaces/{id}:view</c> for, or that are Open.
    /// </remarks>
    protected override bool ResourceDecidesAccess => true;

    /// <inheritdoc />
    protected override bool Searchable => true;

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Streams one page of the workspaces the caller may view, in name order, sized by ?skip= and ?take=. ?q= finds text in the name and in the description, as " +
        "?match= says and as far as the DescriptionSearchReach setting reaches; ?id= keeps those ids; ?total=true adds how many of those the caller may view. With " +
        "any of the three, the page and hasMore count only workspaces the caller may view; without them a page can carry fewer workspaces than its size.";

    /// <inheritdoc />
    /// <remarks>
    /// One level down: the access policy reads each workspace's members, and nothing below them. A request that searches, names ids or asks for a total is
    /// answered after access is decided (FDW-8146, FDW-8294): the selected ids are read first, access is decided on them, and only the page of the
    /// workspaces the caller may view is composed (<see cref="WorkspaceListSelection"/>). A workspace the caller may not view, or one on another page, changes
    /// neither the page, hasMore nor the total, and cannot fail the request.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<ConfigurationPage<IWorkspaceImplementationConfiguration>>> LoadPage(
        PaginatedListRequest paging, CancellationToken ct)
        => Search.Search is null && Search.Ids.Count == 0 && !Search.IncludeTotal
            ? _provider.Get(paging.Skip, paging.Take, ConfigurationLevels.Children, ct)
            : new WorkspaceListSelection(_provider, _access, Admits, Logger.ForOwner<WorkspaceListSelection>())
                .Page(Search.IdFilter(nameof(DomainConfiguration.Id)), Search.Search, paging.Skip, paging.Take, Search.IncludeTotal, ConfigurationLevels.Children, ct);

    /// <summary>Leaves out a workspace the caller may not view.</summary>
    /// <param name="item">The workspace.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Success carrying whether the caller may view it; the policy's failure when it could not decide.</returns>
    /// <remarks>
    /// Listing is having it (FDW-937): a workspace is listed for exactly the callers who may view it. One
    /// the caller may not view is left out, not reported: the policy has already logged why, and a
    /// listing that named it would be the very disclosure the refusal prevents. A page can therefore
    /// carry fewer workspaces than its size. A decision that could not be made ends the page instead,
    /// so an outage is never answered as a shorter list.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async ValueTask<Result<bool>> Admits(IWorkspaceImplementationConfiguration item, CancellationToken ct)
    {
        var inOrganization = InOrganization(item);
        if (!inOrganization.HasSucceeded(out var inOrganizationValue) || !inOrganizationValue) return inOrganization;

        var holds = HoldsItemType(item);
        if (!holds.HasSucceeded(out var holdsValue) || !holdsValue) return holds;

        var views = await _access.MayView(item, ct).ConfigureAwait(false);
        if (views.IsCancelled) return views.PassUp<bool>();
        return WorkspaceAccessRefusals.IsUndetermined(views)
            ? views.PassUp<bool>()
            : Result<bool>.Succeeded(views.IsSuccess);
    }

    // ?organizationId= lists one organization's workspaces (FDW-2338); left out, every workspace the caller may view is listed.
    [ReturnsResultCodes(20011)]
    private Result<bool> InOrganization(IWorkspaceImplementationConfiguration item)
    {
        var asked = HttpContext.Request.Query["organizationId"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(asked)) return Result<bool>.Succeeded(true);

        return Guid.TryParse(asked, out var organizationId)
            ? Result<bool>.Succeeded(item.OrganizationId == organizationId)
            : Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceOrganizationInvalid"), Logger,
                ResultDetails.Create("name", "(list)", "value", asked, "reason", "is not a Guid"));
    }

    // ?itemType= lists the workspaces that may hold items of one type; left out, every workspace the caller may view is listed.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<bool> HoldsItemType(IWorkspaceImplementationConfiguration item)
    {
        var asked = HttpContext.Request.Query["itemType"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(asked)) return Result<bool>.Succeeded(true);

        var itemType = WorkspaceItemTypes.ByName(asked);
        return ReferenceEquals(itemType, WorkspaceItemTypes.NotFound)
            ? Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceItemTypeUnknown"), Logger,
                ResultDetails.Create("name", "(list)", "value", asked, "kinds", string.Join(", ", WorkspaceItemTypes.All().Select(known => known.Name))))
            : Result<bool>.Succeeded(WorkspaceItemAllowance.Holds(item, itemType));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<WorkspaceSummaryResponse>> ToSummary(IWorkspaceImplementationConfiguration item, CancellationToken ct)
    {
        var ownership = await WorkspaceOwnershipReader.Read(Resolve<IOrganizationConfigurationProvider>(), item, Logger, ct).ConfigureAwait(false);
        return !ownership.HasSucceeded(out var ownershipValue)
            ? ownership.PassUp<WorkspaceSummaryResponse>()
            : Result<WorkspaceSummaryResponse>.Succeeded(WorkspaceResponseMapper.ToSummary(item, ownershipValue!));
    }
}
