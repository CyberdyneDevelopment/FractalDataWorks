using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.Extensions.Logging;
using Fdw.Services.Organizations;
using Fdw.Services.Organizations.Configuration;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Base endpoint for listing the organizations of the caller's tenant, one page at a time: <c>GET /organizations</c>,
/// under <c>organizations:read</c> (FDW-1010, FDW-1016).
/// </summary>
/// <remarks>
/// The page is one read of the organization domain table. ConfigurationDb has no row-level policy on the
/// tenant schema, so the endpoint scopes the read to the caller's tenant itself, through
/// <see cref="TenantOrganizations"/>, which filters on the <c>tenantId</c> claim of the token. A token with no tenant is refused with its own failure rather than
/// answered with an empty page: "your tenant has no organizations" and "you have no tenant" are
/// different facts.
/// </remarks>
public abstract class ListOrganizationsEndpointBase : CrudPageEndpointBase<OrganizationDomainConfiguration, OrganizationSummaryResponse>
{
    private readonly IDomainRecordProvider<OrganizationDomainConfiguration> _organizations;

    /// <summary>Initializes a new instance of the <see cref="ListOrganizationsEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="organizations">Reads the page of organizations.</param>
    protected ListOrganizationsEndpointBase(ILogger<ListOrganizationsEndpointBase> logger, IDomainRecordProvider<OrganizationDomainConfiguration> organizations) : base(logger)
    {
        _organizations = organizations;
    }

    /// <summary>Gets the resource name used for the route and the default policy: <c>/organizations</c>, <c>organizations:read</c>.</summary>
    protected override string ResourceName => "organizations";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ConfigurationPage<OrganizationDomainConfiguration>>> LoadPage(
        PaginatedListRequest paging, CancellationToken ct)
    {
        var tenant = TenantOrganizations.CallerTenant(User, Logger, "list organizations");
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp<ConfigurationPage<OrganizationDomainConfiguration>>();

        OrganizationEndpointLog<CrudPageEndpointBase<OrganizationDomainConfiguration, OrganizationSummaryResponse>>.ListingOrganizations(Logger, tenantValue.ToString());

        return await _organizations.Get(TenantOrganizations.Query(tenantValue, paging.Skip, paging.Take), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<OrganizationSummaryResponse>> ToSummary(
        OrganizationDomainConfiguration item, CancellationToken ct)
        => Task.FromResult(Result<OrganizationSummaryResponse>.Succeeded(new OrganizationSummaryResponse
        {
            Id = item.Id,
            Name = item.Name,
            Slug = item.Slug,
            IsDefault = item.IsDefault,
            IsAdminOrg = item.IsAdminOrg,
            IsActive = item.IsActive,
            DefaultWorkspaceId = item.DefaultWorkspaceId,
        }));
}
