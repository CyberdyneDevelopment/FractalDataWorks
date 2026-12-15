namespace Fdw.Services.Workspaces;

/// <summary>What the calling user may do to one workspace's own things, worked out for several workspaces at once (FDW-8015).</summary>
/// <param name="AsMember">Whether the caller owns the workspace or is a member whose role writes (<see cref="IWorkspaceAccessPolicy.WritesAsMember"/>).</param>
/// <param name="ByRule">Whether the caller may change the workspace (<see cref="IWorkspaceAccessPolicy.MayWrite"/>), the platform permission included.</param>
public sealed record WorkspaceWriteStanding(bool AsMember, bool ByRule);
