using System;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>The first administrator of a new organization, and where its starting roles come from (FDW-1758).</summary>
/// <param name="UserId">The person; they must have an account and belong to the tenant.</param>
/// <param name="RoleName">The role, among those copied, the person holds.</param>
/// <param name="CopyRolesFrom">The organization of the same tenant whose roles the new one starts with.</param>
public sealed record NewOrganizationAdministrator(Guid UserId, string RoleName, Guid CopyRolesFrom);
