using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Data;

namespace Fdw.Services.Workspaces;

/// <summary>
/// The fields every workspace implementation carries: what <c>workspace.WorkspaceConfiguration</c> holds for a workspace, whichever type it is (FDW-9443).
/// </summary>
/// <remarks>
/// <para>
/// A workspace is of one type, a <see cref="WorkspaceTypeBase"/> option, named by the <c>Implementation</c> of its domain row. Each type has its own configuration
/// record, derived from this class, and the records carry the same fields, so they share the one table: the table says nothing of the type, the domain row does.
/// The children (members, resources, relationships, membership requests, promotions) are declared on each record, where the child cascade attribute is read.
/// </para>
/// </remarks>
public abstract class WorkspaceConfigurationBase
{
    /// <summary>Gets or sets the name of the domain the record belongs to.</summary>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Domain { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the workspace type this record is of: the <c>Implementation</c> of the domain row.</summary>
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

    /// <summary>Gets or sets the lifecycle status: Draft, Active, Paused or Archived.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Gets or sets who can find this project: Private, Discoverable or Open.</summary>
    public string Visibility { get; set; } = string.Empty;

    /// <summary>Gets or sets what happens when someone asks to join: Closed, RequestToJoin or AutoApprove.</summary>
    public string JoinPolicy { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the member role an AutoApprove workspace grants to whoever asks: required when
    /// <see cref="JoinPolicy"/> is AutoApprove and null otherwise (FDW-1070). Never Owner or Steward:
    /// a role that manages members is never handed to whoever asks.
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
}
