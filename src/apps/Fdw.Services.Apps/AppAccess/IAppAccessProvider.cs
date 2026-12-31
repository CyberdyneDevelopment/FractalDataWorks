using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Apps.Configuration;

namespace Fdw.Services.Apps;

/// <summary>Reads and changes which apps a tenant and an organization have, and reads the apps a person gets (FDW-9996, FDW-9997).</summary>
/// <remarks>
/// A tenant has the apps that were switched on for it and no other: nothing is given to it on its own. An organization has every app its tenant has, except those switched
/// off for it: it narrows what its tenant has and never adds to it. A call about a tenant or an organization first asks whether the caller holds the right for it. An app
/// that was deleted is no longer listed, whoever had it.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IAppAccessProvider
{
    /// <summary>Lists every app the caller can see, each with whether the tenant has it.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The apps in name order; a refusal when the caller does not hold <c>tenants:read</c> for the tenant.</returns>
    Task<Result<IReadOnlyList<AppState>>> ForTenant(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>Switches one app on or off for a tenant. Switching it to the state it is already in writes nothing.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="app">The app's name or its slug.</param>
    /// <param name="enabled">Whether the tenant has the app from now on.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The app as it stands for the tenant; a refusal when the caller does not hold <c>tenants:write</c> for the tenant, or there is no such app.</returns>
    Task<Result<AppState>> SetForTenant(Guid tenantId, string app, bool enabled, CancellationToken cancellationToken = default);

    /// <summary>Lists the apps an organization's tenant has, each with whether the organization has it too.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The apps in name order; a refusal when the caller does not hold <c>organizations:read</c> for the organization, or there is no such organization.</returns>
    Task<Result<IReadOnlyList<AppState>>> ForOrganization(Guid organizationId, CancellationToken cancellationToken = default);

    /// <summary>Switches one app of its tenant on or off for an organization. Switching it to the state it is already in writes nothing.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="app">The app's name or its slug.</param>
    /// <param name="enabled">Whether the organization has the app from now on.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// The app as it stands for the organization; a refusal when the caller does not hold <c>organizations:write</c> for the organization, there is no such organization or
    /// app, or its tenant does not have the app.
    /// </returns>
    Task<Result<AppState>> SetForOrganization(Guid organizationId, string app, bool enabled, CancellationToken cancellationToken = default);

    /// <summary>Lists the apps the signed-in person has: those of the tenant they act in, without the ones switched off for the organization they act in, if any.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The apps with their services, in name order, none when the tenant has none; a refusal when nobody is signed in.</returns>
    Task<Result<IReadOnlyList<IAppImplementationConfiguration>>> ForCaller(CancellationToken cancellationToken = default);
}
