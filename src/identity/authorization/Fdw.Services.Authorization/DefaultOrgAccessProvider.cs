using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authorization;

/// <summary>
/// Reads org-tier access grants from <c>tenant.TenantOrgAccess</c> via
/// <see cref="TenantOrgAccessConfigurationProvider"/>.
/// </summary>
public sealed class DefaultOrgAccessProvider : IOrgAccessProvider
{
    private readonly TenantOrgAccessConfigurationProvider _provider;
    private readonly ILogger<DefaultOrgAccessProvider> _logger;

    /// <summary>Initializes a new instance of <see cref="DefaultOrgAccessProvider"/>.</summary>
    public DefaultOrgAccessProvider(
        TenantOrgAccessConfigurationProvider provider,
        ILogger<DefaultOrgAccessProvider>? logger = null)
    {
        _provider = provider;
        _logger = logger ?? NullLogger<DefaultOrgAccessProvider>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<TenantOrgAccessConfiguration>>> Get(
        Guid userId,
        Guid tenantId,
        Guid orgId,
        CancellationToken cancellationToken = default)
    {
        AuthorizationLog<DefaultOrgAccessProvider>.OrgAccessQueryStarted(_logger, userId, orgId);

        var result = await _provider.Get(userId, tenantId, orgId, cancellationToken).ConfigureAwait(false);

        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (result.IsCancelled)
            return result.PassUp<IReadOnlyList<TenantOrgAccessConfiguration>>();

        if (!result.HasSucceeded(out var resultValue))
        {
            return result.Caused(AuthorizationLog<DefaultOrgAccessProvider>.OrgAccessQueryFailed(_logger, userId, orgId)).WithoutValue()
                .PassUp<IReadOnlyList<TenantOrgAccessConfiguration>>();
        }

        AuthorizationLog<DefaultOrgAccessProvider>.OrgAccessGrantsLoaded(_logger, resultValue!.Count, userId, orgId);
        return result;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<TenantOrgAccessConfiguration>>> Get(
        Guid userId,
        CancellationToken cancellationToken = default)
        => await _provider.Get(userId, cancellationToken).ConfigureAwait(false);
}
