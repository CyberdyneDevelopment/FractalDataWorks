using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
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
    protected override Task<IGenericResult<ConfigurationPage<IWorkspaceImplementationConfiguration>>> LoadPage(
        PaginatedListRequest paging, CancellationToken ct)
    {
        // A name that is not a workspace type is refused before any page is read, so a list with no workspace in it is refused too, never answered as empty.
        var asked = WorkspaceLifecycleValidator.ValidateImplementation("(list)", AskedImplementation(), Logger);
        return asked.IsFailure
            ? Task.FromResult(asked.ToNewResult<ConfigurationPage<IWorkspaceImplementationConfiguration>>())
            : LoadSelected(paging, ct);
    }

    private Task<IGenericResult<ConfigurationPage<IWorkspaceImplementationConfiguration>>> LoadSelected(PaginatedListRequest paging, CancellationToken ct)
        => Search.Search is null && Search.Ids.Count == 0 && !Search.IncludeTotal
            ? _provider.Get(paging.Skip, paging.Take, ConfigurationLevels.Children, ct)
            : new WorkspaceListSelection(_provider, _access, Admits, Logger)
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
    protected override async ValueTask<IGenericResult<bool>> Admits(IWorkspaceImplementationConfiguration item, CancellationToken ct)
    {
        var inOrganization = InOrganization(item);
        if (inOrganization.IsFailure || !inOrganization.Value) return inOrganization;

        var inType = InImplementation(item);
        if (inType.IsFailure || !inType.Value) return inType;

        var views = await _access.MayView(item, ct).ConfigureAwait(false);
        return WorkspaceAccessRefusals.IsUndetermined(views)
            ? views.ToNewResult<bool>()
            : GenericResult<bool>.Success(views.IsSuccess);
    }

    // The implementation the request asks for, or null when it asks for none (an empty ?implementation= asks for none, as an empty ?organizationId= does).
    private string? AskedImplementation()
    {
        var asked = HttpContext.Request.Query["implementation"].FirstOrDefault();
        return string.IsNullOrWhiteSpace(asked) ? null : asked;
    }

    /// <summary>Whether the workspace is of the type the request asks for; with none asked, every workspace is.</summary>
    /// <remarks>?implementation= lists one type's workspaces (FDW-9443); the name is checked once, before the page is read (<see cref="AskedImplementation"/>). The type read is the one the row's domain row names, so a row naming none that is registered ends the list with its coded failure.</remarks>
    private IGenericResult<bool> InImplementation(IWorkspaceImplementationConfiguration item)
    {
        var asked = AskedImplementation();
        if (asked is null) return GenericResult<bool>.Success(true);

        var stored = WorkspaceTypeReader.Read(item, Logger);
        return stored.IsFailure
            ? stored.ToNewResult<bool>()
            : GenericResult<bool>.Success(ReferenceEquals(stored.Value, WorkspaceTypes.ByName(asked)));
    }

    /// <summary>Whether the workspace belongs to the organization the request asks for; with no organization asked, every workspace does. An organization that is not a Guid is refused.</summary>
    /// <remarks>Each item carries the tenant that owns it and the organization that names it as its default (FDW-1101).</remarks>
    // ?organizationId= lists one organization's workspaces (FDW-2338); left out, every workspace the caller may view is listed.
    private IGenericResult<bool> InOrganization(IWorkspaceImplementationConfiguration item)
    {
        var asked = HttpContext.Request.Query["organizationId"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(asked)) return GenericResult<bool>.Success(true);

        return Guid.TryParse(asked, out var organizationId)
            ? GenericResult<bool>.Success(item.OrganizationId == organizationId)
            : GenericResult<bool>.Failure(
                WorkspacesResultCodes.ByName("WorkspaceOrganizationInvalid"), Logger,
                ResultDetails.Create("name", "(list)", "value", asked, "reason", "is not a Guid"));
    }

    protected override async Task<IGenericResult<WorkspaceSummaryResponse>> ToSummary(IWorkspaceImplementationConfiguration item, CancellationToken ct)
    {
        var ownership = await WorkspaceOwnershipReader.Read(Resolve<IOrganizationConfigurationProvider>(), item, Logger, ct).ConfigureAwait(false);
        return ownership.IsFailure
            ? ownership.ToNewResult<WorkspaceSummaryResponse>()
            : WorkspaceResponseMapper.ToSummary(item, ownership.Value!, Logger);
    }
}
