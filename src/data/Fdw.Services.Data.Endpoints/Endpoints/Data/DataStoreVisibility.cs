using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// The organizations a data store is narrowed to, as the create, update and read routes state them: a request's organizations become the visibility group the store's
/// rows carry, and a store's group is answered as its organizations. An organization the request names must be one of the store's tenant.
/// </summary>
public static class DataStoreVisibility
{
    /// <summary>The visibility group for the organizations a request names; null for none.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="stores">Reads and makes the visibility groups.</param>
    /// <param name="organizations">Reads the organizations the request names.</param>
    /// <param name="storeName">The data store, for the messages.</param>
    /// <param name="ownerTenantId">The tenant the store belongs to; null when no tenant is in force, which no organization belongs to.</param>
    /// <param name="organizationIds">The organizations the request names.</param>
    /// <param name="logger">Logs a refusal.</param>
    /// <param name="ct">Cancels the reads and the write.</param>
    /// <returns>The group, null for no organizations, or a failure naming an organization that does not exist or is another tenant's.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<Guid?>> GroupFor<TOwner>(
        IDataStoreConfigurationProvider stores, IOrganizationConfigurationProvider organizations, string storeName, Guid? ownerTenantId, IList<Guid> organizationIds, ILogger<TOwner> logger,
        CancellationToken ct)
    {
        var named = organizationIds.Distinct().ToList();
        if (named.Count == 0) return Result<Guid?>.NoValue();

        var found = await organizations.Get(named, 0, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var stated)) return found.PassUp<Guid?>();

        var byId = (stated ?? []).ToDictionary(organization => organization.Id);
        foreach (var id in named)
        {
            if (!byId.TryGetValue(id, out var organization))
                return Failure.From(DataStoreVisibilityLog<TOwner>.OrganizationNotFound(logger, storeName, id));
            if (organization.TenantId != ownerTenantId)
                return Failure.From(DataStoreVisibilityLog<TOwner>.OrganizationOfAnotherTenant(logger, storeName, id));
        }

        return await stores.VisibilityGroupOf(named, ct).ConfigureAwait(false);
    }

    /// <summary>States on a store's detail the organizations its visibility group stands for.</summary>
    /// <param name="stores">Reads the visibility groups.</param>
    /// <param name="detail">The detail to fill.</param>
    /// <param name="visibilityGroupId">The store's group, or null.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>Success, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Show(IDataStoreConfigurationProvider stores, DataStoreDetailResponse detail, Guid? visibilityGroupId, CancellationToken ct)
    {
        var seeing = await stores.OrganizationsSeeing(visibilityGroupId, ct).ConfigureAwait(false);
        if (!seeing.HasSucceeded(out var seen) || seen is null) return seeing.PassUp();

        detail.VisibleToOrganizations = [.. seen];
        return Result.Succeeded();
    }

    /// <summary>A store's detail with the organizations its visibility group stands for.</summary>
    /// <param name="stores">Reads the visibility groups.</param>
    /// <param name="detail">The detail to fill.</param>
    /// <param name="visibilityGroupId">The store's group, or null.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The detail, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<DataStoreDetailResponse>> Answered(IDataStoreConfigurationProvider stores, DataStoreDetailResponse detail, Guid? visibilityGroupId, CancellationToken ct)
    {
        var shown = await Show(stores, detail, visibilityGroupId, ct).ConfigureAwait(false);
        return shown.IsSuccess ? Result<DataStoreDetailResponse>.Succeeded(detail) : shown.PassUp<DataStoreDetailResponse>();
    }
}
