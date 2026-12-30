using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>
/// Reads the definitions of one kind that bear on an organization (FDW-3398): the platform's, its tenant's and its own. The application
/// implements it over its own storage, one for each kind of definition; <see cref="ScopedDefinitions"/> decides which one is in force.
/// </summary>
/// <typeparam name="T">The kind of definition.</typeparam>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDocumentDefinitions<T>
    where T : IScopedDefinition
{
    /// <summary>Lists the platform's definitions of the kind, the tenant's and, when an organization is named, the organization's.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="organizationId">The organization, or null for the tenant's own view.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rows of the three levels, as they are stored; an empty list when none of them defines anything of the kind.</returns>
    Task<Result<IReadOnlyList<T>>> Rows(Guid tenantId, Guid? organizationId, CancellationToken cancellationToken = default);

    /// <summary>Saves a definition, new or changed, at the level its <see cref="IScopedDefinition.TenantId"/> and <see cref="IScopedDefinition.OrganizationId"/> name.</summary>
    /// <param name="definition">The definition.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success once saved, or a failure coded <c>PublicIdInvalid</c> when the id is not a UUIDv7, or <c>DocumentDefinitionLocked</c> when a level above locked its code.</returns>
    Task<Result> Save(T definition, CancellationToken cancellationToken = default);

    /// <summary>Removes a definition the tenant or organization holds.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="organizationId">The organization that holds it, or null for one the tenant holds.</param>
    /// <param name="definitionId">The definition's public id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success once removed, or a failure coded <c>DocumentDefinitionNotFound</c> (details <c>Kind</c>, <c>DefinitionId</c>, <c>TenantId</c> and, for an organization's, <c>OrganizationId</c>) when that level holds none of that id.</returns>
    Task<Result> Remove(Guid tenantId, Guid? organizationId, Guid definitionId, CancellationToken cancellationToken = default);
}
