using System;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>The first administrator of a new tenant (FDW-1578).</summary>
/// <param name="UserId">The person; they must already have an account.</param>
/// <param name="RoleName">The role the person is given in the new tenant, which the caller must hold the rights of.</param>
public sealed record NewTenantAdministrator(Guid UserId, string RoleName);
