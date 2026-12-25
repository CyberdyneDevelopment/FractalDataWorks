namespace Fdw.Services.Workspaces;

/// <summary>What the calling user may do with one workspace's own items of a type, worked out for several workspaces at once (FDW-8015).</summary>
/// <param name="AsMember">Whether the caller owns the workspace or is a member whose role changes them (<see cref="IWorkspaceAccessPolicy.ManagesAsMember"/>).</param>
/// <param name="ByRule">Whether the caller may change them (<see cref="IWorkspaceAccessPolicy.MayManageItems"/>), the platform permission included.</param>
public sealed record WorkspaceItemStanding(bool AsMember, bool ByRule);
