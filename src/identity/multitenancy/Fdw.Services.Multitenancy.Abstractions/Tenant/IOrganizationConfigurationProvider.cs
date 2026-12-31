using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>Supplies the configured organizations: a member whole, found by its id, its name or its slug.</summary>
/// <remarks>
/// An organization's name and slug are its own within its tenant. A caller who sees several tenants may have two organizations answer to one text; that read is
/// refused as ambiguous, and the caller reads by id. An organization that is not there, or that the caller cannot see, is a success with no value.
/// A page of organizations is read as domain records, through <c>IDomainRecordProvider</c> of <c>OrganizationDomainConfiguration</c>, which the same provider answers.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IOrganizationConfigurationProvider
    : IDomainConfigurationProvider<IOrganizationImplementationConfiguration>
{
    /// <summary>Gets the default organization of a tenant: the one a request uses when it states none.</summary>
    /// <param name="tenantId">The tenant's durable id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The organization; a not-found failure when the tenant has no default organization the caller can see.</returns>
    Task<Result<IOrganizationImplementationConfiguration>> GetDefault(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>Reads the organizations with these ids, in the same statements for each key chunk of them, never one at a time (FDW-8015).</summary>
    /// <param name="ids">The organizations' durable ids, any number: they are read the gateway's key chunk at a time.</param>
    /// <param name="levels">How many levels of children to read.</param>
    /// <param name="options">Whether the members another domain supplies are filled.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The organizations found, read as the caller: one the caller cannot see, or that is not there, is absent.</returns>
    Task<Result<IReadOnlyList<IOrganizationImplementationConfiguration>>> Get(
        IReadOnlyCollection<Guid> ids, int levels, ConfigurationReadOptions options, CancellationToken cancellationToken = default);

    /// <summary>Rereads an organization in one unit of work, changes that record and writes it, only when no other change got there first.</summary>
    /// <param name="id">The organization's durable id.</param>
    /// <param name="change">Makes the change to the stored record, or refuses it; nothing is written when it refuses.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The record as it was written; otherwise why nothing was.</returns>
    Task<Result<IOrganizationImplementationConfiguration>> Change(
        Guid id, Func<IOrganizationImplementationConfiguration, Result> change, CancellationToken cancellationToken = default);
}
