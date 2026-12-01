namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>Who makes a change in the scenarios of a workspace that owns data (FDW-8121).</summary>
/// <param name="Permissions">The permissions the caller holds.</param>
/// <param name="GlobalTenant">Whether the caller is signed in to the global tenant.</param>
/// <param name="IsMember">Whether the caller is a member of the owning workspace.</param>
public sealed record OwnedWorkspaceCaller(string[] Permissions, bool GlobalTenant, bool IsMember)
{
    private static readonly string[] Administers = ["datastores:write", "workspaces:write", "workspaces:members", "workspaces:delete"];

    /// <summary>Gets a tenant's administrator who is no member of the workspace.</summary>
    public static OwnedWorkspaceCaller TenantAdministrator => new(Administers, GlobalTenant: false, IsMember: false);

    /// <summary>Gets a platform administrator who is no member of the workspace.</summary>
    public static OwnedWorkspaceCaller PlatformAdministrator => new([.. Administers, "datastores:override-owner"], GlobalTenant: true, IsMember: false);

    /// <summary>Gets a member of the workspace whose role writes and manages members.</summary>
    public static OwnedWorkspaceCaller Member => new([], GlobalTenant: false, IsMember: true);
}
