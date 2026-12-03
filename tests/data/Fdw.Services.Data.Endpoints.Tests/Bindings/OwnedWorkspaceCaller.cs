namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>Who makes a change in the scenarios of a workspace that owns data (FDW-8121).</summary>
/// <param name="Permissions">The permissions the caller holds.</param>
/// <param name="GlobalTenant">Whether the caller is signed in to the global tenant.</param>
/// <param name="IsMember">Whether the caller is a member of the owning workspace.</param>
/// <param name="SignedIn">Whether the caller is signed in.</param>
public sealed record OwnedWorkspaceCaller(string[] Permissions, bool GlobalTenant, bool IsMember, bool SignedIn)
{
    private static readonly string[] Administers = ["datastores:write", "workspaces:write", "workspaces:members", "workspaces:delete"];

    /// <summary>Gets a tenant's administrator who is no member of the workspace.</summary>
    public static OwnedWorkspaceCaller TenantAdministrator => new(Administers, GlobalTenant: false, IsMember: false, SignedIn: true);

    /// <summary>Gets a platform administrator who is no member of the workspace.</summary>
    public static OwnedWorkspaceCaller PlatformAdministrator =>
        new([.. Administers, "datastores:override-owner"], GlobalTenant: true, IsMember: false, SignedIn: true);

    /// <summary>Gets a member of the workspace whose role writes and manages members.</summary>
    public static OwnedWorkspaceCaller Member => new([], GlobalTenant: false, IsMember: true, SignedIn: true);

    /// <summary>Gets a signed-in caller who reads data stores and may not write them.</summary>
    public static OwnedWorkspaceCaller StoreReader => new(["datastores:read"], GlobalTenant: false, IsMember: false, SignedIn: true);

    /// <summary>Gets a signed-in caller who writes data stores and no workspace, and is no member of this one.</summary>
    public static OwnedWorkspaceCaller StoreWriter => new(["datastores:write"], GlobalTenant: false, IsMember: false, SignedIn: true);

    /// <summary>Gets a caller who is not signed in.</summary>
    public static OwnedWorkspaceCaller NotSignedIn => new([], GlobalTenant: false, IsMember: false, SignedIn: false);
}
