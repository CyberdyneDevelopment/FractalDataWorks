using System;
using System.Collections.Generic;
using Fdw.Configuration;

namespace Fdw.Services.Workspaces;

/// <summary>The contract of a workspace template.</summary>
public interface IWorkspaceTemplateImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets or sets what one workspace made from the template is called, such as "Data workspace".</summary>
    string SingularName { get; set; }

    /// <summary>Gets or sets what several of them are called, such as "Data workspaces".</summary>
    string PluralName { get; set; }

    /// <summary>Gets or sets whether the template is offered to a person who makes a workspace. One that is not may still be the one an organization's workspace is made from.</summary>
    bool IsOffered { get; set; }

    /// <summary>Gets or sets whether a request that names no template gets this one. One in a tenant at most; a tenant's own goes before the one every tenant shares.</summary>
    bool IsDefault { get; set; }

    /// <summary>Gets or sets whether data work is developed in a workspace made from the template.</summary>
    bool HoldsDevelopmentWork { get; set; }

    /// <summary>Gets or sets whether finished data work may be promoted into a workspace made from the template.</summary>
    bool AcceptsPromotions { get; set; }

    /// <summary>Gets or sets the optional tenant scope.</summary>
    Guid? TenantId { get; set; }

    /// <summary>Gets or sets the optional row-level visibility group.</summary>
    Guid? VisibilityGroupId { get; set; }

    /// <summary>Gets or sets whether this is the current active version of the row.</summary>
    bool IsCurrent { get; set; }

    /// <summary>Gets or sets whether the row has been soft-deleted.</summary>
    bool IsDeleted { get; set; }

    /// <summary>Gets or sets the original creation date from the source system.</summary>
    DateTimeOffset? SrcCreateDate { get; set; }

    /// <summary>Gets or sets the timestamp when the row was created.</summary>
    DateTimeOffset CreateDate { get; set; }

    /// <summary>Gets or sets the database user who created the row.</summary>
    string CreateBy { get; set; }

    /// <summary>Gets or sets the application user on whose behalf the row was created.</summary>
    string CreateOnBehalfOf { get; set; }

    /// <summary>Gets or sets the timestamp when the row was last modified.</summary>
    DateTimeOffset ModifyDate { get; set; }

    /// <summary>Gets or sets the database user who last modified the row.</summary>
    string ModifyBy { get; set; }

    /// <summary>Gets or sets the application user on whose behalf the row was last modified.</summary>
    string ModifyOnBehalfOf { get; set; }

    /// <summary>Gets or sets the types of item a workspace made from the template may hold.</summary>
    IList<WorkspaceTemplateItemTypeConfiguration> ItemTypes { get; set; }

    /// <summary>Gets or sets the roles a workspace made from the template starts with, other than Owner and Steward.</summary>
    IList<WorkspaceTemplateRoleConfiguration> Roles { get; set; }

    /// <summary>Gets or sets what each of those roles may do with the items of each type.</summary>
    IList<WorkspaceTemplateRoleRightConfiguration> RoleRights { get; set; }
}
