using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Workspaces;

/// <summary>Maps to <c>workspace.WorkspaceTemplateConfiguration</c>: what a workspace made from the template starts with.</summary>
/// <remarks>
/// A workspace gets a copy of the item types, roles and rights, so a later change of the template changes no workspace. A template in the global tenant is offered to every
/// tenant; a tenant may have its own beside them.
/// </remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "WorkspaceTemplate", ServiceType = "WorkspaceTemplate")]
public sealed partial class WorkspaceTemplateConfiguration : IWorkspaceTemplateImplementationConfiguration
{
    /// <summary>Gets or sets the name of the domain the record belongs to.</summary>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Domain { get; set; } = string.Empty;

    /// <summary>Gets or sets the <c>Implementation</c> of the domain row, always <see cref="WorkspaceTemplateConfigurationProvider.ImplementationName"/>.</summary>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Implementation { get; set; } = string.Empty;

    /// <summary>Gets or sets the durable logical identity, minted by the caller before insert.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the template's name, unique in its tenant.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets what one workspace made from the template is called, such as "Data workspace".</summary>
    public string SingularName { get; set; } = string.Empty;

    /// <summary>Gets or sets what several of them are called, such as "Data workspaces".</summary>
    public string PluralName { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the template is offered to a person who makes a workspace. One that is not may still be the one an organization's workspace is made from.</summary>
    public bool IsOffered { get; set; }

    /// <summary>Gets or sets whether a request that names no template gets this one. One in a tenant at most; a tenant's own goes before the one every tenant shares.</summary>
    public bool IsDefault { get; set; }

    /// <summary>Gets or sets whether data work is developed in a workspace made from the template.</summary>
    public bool HoldsDevelopmentWork { get; set; }

    /// <summary>Gets or sets whether finished data work may be promoted into a workspace made from the template.</summary>
    public bool AcceptsPromotions { get; set; }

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

    /// <summary>Gets or sets the types of item a workspace made from the template may hold.</summary>
    [ConfigurationChildCascade(typeof(AuthoritativeChildCascade))]
    public IList<WorkspaceTemplateItemTypeConfiguration> ItemTypes { get; set; } = [];

    /// <summary>Gets or sets the roles a workspace made from the template starts with, other than Owner and Steward.</summary>
    [ConfigurationChildCascade(typeof(AuthoritativeChildCascade))]
    public IList<WorkspaceTemplateRoleConfiguration> Roles { get; set; } = [];

    /// <summary>Gets or sets what each of those roles may do with the items of each type.</summary>
    [ConfigurationChildCascade(typeof(AuthoritativeChildCascade))]
    public IList<WorkspaceTemplateRoleRightConfiguration> RoleRights { get; set; } = [];
}
