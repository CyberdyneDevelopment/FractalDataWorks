using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>
/// The write side of organizations (FDW-1758), beside the reads of <see cref="IOrganizationConfigurationProvider"/>.
/// </summary>
/// <remarks>
/// It is the one way an organization is made, with what the request asks to have made with it (<see cref="NewOrganization.Parts"/>): its default workspace, its starting
/// roles and first administrator. Who may make one is the caller's to settle first. It refuses what would damage the organizations themselves: a slug another organization
/// of the tenant has, a change to an organization that does not exist, and disabling or removing the default organization of a tenant, which
/// the tenant's people act in until they choose another.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IOrganizationWriter
{
    /// <summary>Says whether what a request asks to have made with an organization can be made, before anything is written.</summary>
    /// <param name="organization">What the organization is to be.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the refusal.</returns>
    Task<Result> CheckParts(NewOrganization organization, CancellationToken cancellationToken = default);

    /// <summary>Makes an organization and what the request asks to have made with it: all of it or none.</summary>
    /// <param name="organization">What the organization is, and what is made with it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new organization's id, or the reason it was not made.</returns>
    Task<Result<Guid>> Create(NewOrganization organization, CancellationToken cancellationToken = default);

    /// <summary>Changes the parts of an organization that the change states.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="change">What to change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the reason the organization was not changed.</returns>
    Task<Result> Update(Guid organizationId, OrganizationChange change, CancellationToken cancellationToken = default);

    /// <summary>Removes an organization that was just made, with what was made with it, because the thing it was made for could not be finished.</summary>
    /// <param name="organization">The request it was made from, which states its <see cref="NewOrganization.Id"/>.</param>
    /// <param name="cancellationToken">Cancels the wait; the removal runs to its end.</param>
    /// <returns>Success, also when there is no such organization; or a failure that names what was left.</returns>
    Task<Result> Remove(NewOrganization organization, CancellationToken cancellationToken = default);

    /// <summary>Deletes an organization.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the reason the organization was not removed.</returns>
    Task<Result> Delete(Guid organizationId, CancellationToken cancellationToken = default);

    /// <summary>Deletes every organization of a tenant, the default one too, because the tenant itself is being deleted.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Success when none is left, or the first failure.</returns>
    Task<Result> DeleteAll(Guid tenantId, CancellationToken cancellationToken = default);
}
