using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Tenants.Logging;

namespace Fdw.Services.Organizations;

/// <summary>Makes a new tenant's default organization, by creating an organization the way any other is created (FDW-3668, FDW-4225).</summary>
public sealed class DefaultOrganizationOfTenant : ICreatedWith<NewTenant>
{
    private readonly IOrganizationWriter _organizations;
    private readonly ILogger<DefaultOrganizationOfTenant> _logger;

    /// <summary>Initializes a new instance of the <see cref="DefaultOrganizationOfTenant"/> class.</summary>
    /// <param name="organizations">Makes organizations.</param>
    /// <param name="logger">The logger.</param>
    public DefaultOrganizationOfTenant(IOrganizationWriter organizations, ILogger<DefaultOrganizationOfTenant>? logger = null)
    {
        _organizations = organizations;
        _logger = logger ?? NullLogger<DefaultOrganizationOfTenant>.Instance;
    }

    /// <inheritdoc/>
    public string Part => TenantParts.DefaultOrganization;

    /// <inheritdoc/>
    public int Order => 10;

    /// <inheritdoc/>
    /// <remarks>What the organization is to be made with is checked here too, so nothing is written for a tenant whose workspace could not be made.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Check(NewTenant request, CancellationToken cancellationToken = default)
        => request.Organization is not { } organization || string.IsNullOrWhiteSpace(organization.Slug)
            ? Failure.From(TenantWriterLog<DefaultOrganizationOfTenant>.OrganizationSlugRequired(_logger, request.Slug))
            : await _organizations.CheckParts(organization, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Make(NewTenant request, Guid createdId, CancellationToken cancellationToken = default)
        => request.Organization is { } organization
            ? (await _organizations.Create(organization, cancellationToken).ConfigureAwait(false)).WithoutValue()
            : Failure.From(TenantWriterLog<DefaultOrganizationOfTenant>.OrganizationSlugRequired(_logger, request.Slug));

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Remove(NewTenant request, Guid createdId, CancellationToken cancellationToken = default)
        => request.Organization is { } organization
            ? await _organizations.Remove(organization, cancellationToken).ConfigureAwait(false)
            : Result.Succeeded();
}
