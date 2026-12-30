using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces;

/// <summary>Whether the caller decides which roles the workspace has, what each may do and what types of item the workspace holds.</summary>
/// <remarks>
/// Asked of a role that holds every right, never of one that only manages members: whoever writes a role could otherwise give themselves more than they were given.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceQuestions), "ManageRoles")]
public sealed class ManageRolesWorkspaceQuestion : WorkspaceQuestionBase
{
    /// <summary>Initializes a new instance of the <see cref="ManageRolesWorkspaceQuestion"/> class.</summary>
    public ManageRolesWorkspaceQuestion()
        : base("ManageRoles", "the caller neither owns it, is a Steward of it, nor holds workspaces:members")
    {
    }

    /// <inheritdoc />
    public override bool Grants(WorkspaceStanding held)
        => held.IsOwner || held.Holds(WorkspacePermissionNames.ManageMembers) || held.Roles.Any(role => role.HoldsEveryRight);

    /// <inheritdoc />
    /// <remarks>404 when the caller may not view it; 403 once they may.</remarks>
    public override string RefusalCode(bool views) => views ? "WorkspaceRolesNotManageable" : "WorkspaceNotVisible";
}
