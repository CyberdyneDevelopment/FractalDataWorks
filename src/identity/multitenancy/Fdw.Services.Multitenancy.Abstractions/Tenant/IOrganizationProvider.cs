using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>
/// Provides access to organization records backed by <c>tenant.Organization</c>.
/// </summary>
public interface IOrganizationProvider
{
    /// <summary>
    /// Gets an organization by its logical identifier.
    /// </summary>
    Task<IGenericResult<OrganizationConfiguration>> Get(Guid orgId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the organizations with these Ids, in one statement for each key chunk of them, never one at a time (FDW-8015).
    /// </summary>
    /// <param name="ids">The organizations' durable Ids, any number: they are read the gateway's key chunk at a time.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The organizations found, read as the caller: one the caller cannot see, or that is not there, is absent.</returns>
    Task<IGenericResult<IReadOnlyList<OrganizationConfiguration>>> GetSet(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the default organization for a tenant (the one with <c>IsDefault=1</c>).
    /// </summary>
    Task<IGenericResult<OrganizationConfiguration>> GetDefault(Guid tenantId, CancellationToken cancellationToken = default);
}
