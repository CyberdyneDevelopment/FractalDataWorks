using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Tenants.Configuration;

namespace Fdw.Services.Tenants;

/// <summary>Supplies the configured tenants: a member whole, found by its id, its name or its slug, or a page of them as domain records.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ITenantConfigurationProvider
    : IDomainConfigurationProvider<ITenantImplementationConfiguration>,
      IDomainRecordProvider<TenantDomainConfiguration>
{
    /// <summary>Rereads a tenant in one unit of work, changes that record and writes it, only when no other change got there first.</summary>
    /// <param name="id">The tenant's durable id.</param>
    /// <param name="change">Makes the change to the stored record, or refuses it; nothing is written when it refuses.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The record as it was written; otherwise why nothing was.</returns>
    Task<Result<ITenantImplementationConfiguration>> Change(
        Guid id, Func<ITenantImplementationConfiguration, Result> change, CancellationToken cancellationToken = default);

    /// <summary>Reads the deleted tenants, each as it was when it was deleted.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The deleted tenants in name order; empty when there are none.</returns>
    Task<Result<IReadOnlyList<ITenantImplementationConfiguration>>> GetDeleted(CancellationToken cancellationToken = default);

    /// <summary>Brings a deleted tenant back under the id it had, unless another tenant took its name or its slug since.</summary>
    /// <param name="id">The tenant's durable id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The record as it was written; otherwise why nothing was.</returns>
    Task<Result<ITenantImplementationConfiguration>> Restore(Guid id, CancellationToken cancellationToken = default);
}
