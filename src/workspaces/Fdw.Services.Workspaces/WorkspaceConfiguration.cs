using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Data;

namespace Fdw.Services.Workspaces;

/// <summary>Maps to <c>workspace.WorkspaceConfiguration</c>: a workspace, which holds items of any type.</summary>
/// <remarks>
/// There is one kind of workspace. What it may hold is its own list of item types, who may do what with them is its roles, and whether it takes part in promotions is
/// <see cref="HoldsDevelopmentWork"/> and <see cref="AcceptsPromotions"/>.
/// </remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Workspace", ServiceType = "Workspace")]
public sealed partial class WorkspaceConfiguration : IWorkspaceImplementationConfiguration
{
    /// <summary>Gets or sets the name of the domain the record belongs to.</summary>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Domain { get; set; } = string.Empty;

    /// <summary>Gets or sets the <c>Implementation</c> of the domain row, always <see cref="WorkspaceConfigurationProvider.ImplementationName"/>.</summary>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Implementation { get; set; } = string.Empty;


    /// <summary>Gets or sets the durable logical identity, minted by the caller before insert.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the unique workspace name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional display name.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Gets or sets the optional description.</summary>
    // Why [NotStored]: the text is a row of the descriptions table under the description type Workspace, filled by the workspace provider once for every set
    // it reads and written in the unit of the workspace's save (FDW-6208); the column is gone from workspace.WorkspaceConfiguration, so no read selects it and
    // no save writes it. The member stays, so every caller of Description still gets the text.
    [NotStored]
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets how sensitive this data is: the <c>ClassificationId</c> of a <c>DataClassifications</c>
    /// level. <c>NotYetClassified</c> until someone picks one; never empty. Maps to <c>ClassificationId</c> (FDW-938).
    /// </summary>
    public int ClassificationId { get; set; } = DataClassifications.NotYetClassified.Id;

    /// <summary>Gets or sets the question this project exists to answer.</summary>
    public string? Purpose { get; set; }

    /// <inheritdoc />
    public bool HoldsDevelopmentWork { get; set; }

    /// <inheritdoc />
    public bool AcceptsPromotions { get; set; }

    /// <inheritdoc />
    public bool IsPersonal { get; set; }

    /// <summary>Gets or sets the lifecycle status: Draft, Active, Paused or Archived.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Gets or sets who can find this project: Private, Discoverable or Open.</summary>
    public string Visibility { get; set; } = string.Empty;

    /// <summary>Gets or sets what happens when someone asks to join: Closed, RequestToJoin or AutoApprove.</summary>
    public string JoinPolicy { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the member role an AutoApprove workspace grants to whoever asks: required when
    /// <see cref="JoinPolicy"/> is AutoApprove and null otherwise (FDW-1070). One of <see cref="Roles"/>, and never one
    /// that manages members: such a role is not handed to whoever asks.
    /// </summary>
    public string? AutoApproveRole { get; set; }

    /// <summary>Gets or sets the owning user.</summary>
    public Guid OwnerUserId { get; set; }

    /// <summary>
    /// Gets or sets the project-wide seed for generated stand-in values. A fixed seed keeps
    /// stand-ins stable, so a saved chart does not change shape on refresh. A field may override it.
    /// </summary>
    public string? StandInSeed { get; set; }

    /// <summary>Gets or sets the organization the workspace belongs to.</summary>
    public Guid OrganizationId { get; set; }

    /// <summary>Gets or sets the optional tenant scope.</summary>
    public Guid? TenantId { get; set; }

    /// <summary>Gets or sets the optional row-level visibility group.</summary>
    public Guid? VisibilityGroupId { get; set; }

    /// <summary>Gets or sets whether this is the current active version of the row.</summary>
    public bool IsCurrent { get; set; } = true;

    /// <summary>Gets or sets whether the row has been soft-deleted.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Gets or sets the original creation date from the source system.</summary>
    public DateTimeOffset? SrcCreateDate { get; set; }

    /// <summary>Gets or sets the timestamp when the row was created.</summary>
    public DateTimeOffset CreateDate { get; set; }

    /// <summary>Gets or sets the database user who created the row.</summary>
    public string CreateBy { get; set; } = string.Empty;

    /// <summary>Gets or sets the application user on whose behalf the row was created.</summary>
    public string CreateOnBehalfOf { get; set; } = string.Empty;

    /// <summary>Gets or sets the timestamp when the row was last modified.</summary>
    public DateTimeOffset ModifyDate { get; set; }

    /// <summary>Gets or sets the database user who last modified the row.</summary>
    public string ModifyBy { get; set; } = string.Empty;

    /// <summary>Gets or sets the application user on whose behalf the row was last modified.</summary>
    public string ModifyOnBehalfOf { get; set; } = string.Empty;

    /// <summary>Gets or sets the members of this workspace.</summary>
    [ConfigurationChildCascade(typeof(UpsertOnlyChildCascade))]
    public IList<WorkspaceMemberConfiguration> Members { get; set; } = [];

    /// <summary>Gets or sets the resources attached to this workspace.</summary>
    [ConfigurationChildCascade(typeof(UpsertOnlyChildCascade))]
    public IList<WorkspaceResourceConfiguration> Resources { get; set; } = [];

    /// <summary>Gets or sets the declared relationships between this workspace's data sets.</summary>
    [ConfigurationChildCascade(typeof(UpsertOnlyChildCascade))]
    public IList<WorkspaceRelationshipConfiguration> Relationships { get; set; } = [];

    /// <summary>Gets or sets the requests to join this workspace.</summary>
    [ConfigurationChildCascade(typeof(UpsertOnlyChildCascade))]
    public IList<WorkspaceMembershipRequestConfiguration> MembershipRequests { get; set; } = [];

    /// <summary>Gets or sets the items promoted into this workspace from another (FDW-8982).</summary>
    [ConfigurationChildCascade(typeof(UpsertOnlyChildCascade))]
    public IList<WorkspacePromotionConfiguration> Promotions { get; set; } = [];

    /// <summary>Gets or sets the types of item this workspace may hold. An item type a package adds later is held once it is listed here.</summary>
    [ConfigurationChildCascade(typeof(UpsertOnlyChildCascade))]
    public IList<WorkspaceItemTypeConfiguration> ItemTypes { get; set; } = [];

    /// <summary>Gets or sets the roles of this workspace other than Owner and Steward.</summary>
    [ConfigurationChildCascade(typeof(UpsertOnlyChildCascade))]
    public IList<WorkspaceRoleConfiguration> Roles { get; set; } = [];

    /// <summary>Gets or sets what each of those roles may do with the items of each type.</summary>
    [ConfigurationChildCascade(typeof(UpsertOnlyChildCascade))]
    public IList<WorkspaceRoleRightConfiguration> RoleRights { get; set; } = [];
}
