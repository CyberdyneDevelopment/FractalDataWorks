using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Multitenancy.Configuration;

/// <summary>One role a tenant offers, as <c>tenant.TenantRoles</c> holds it.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed partial class TenantRoleRow
{
    /// <summary>Gets or sets the tenant.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets the role.</summary>
    public string Role { get; set; } = string.Empty;
}
