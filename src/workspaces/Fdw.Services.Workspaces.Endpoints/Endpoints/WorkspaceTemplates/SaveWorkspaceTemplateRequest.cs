using System.Collections.Generic;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Adds a template to the caller's tenant, or changes the tenant's one of that name to what is stated.</summary>
public class SaveWorkspaceTemplateRequest
{
    /// <summary>Gets or sets the template's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets what one workspace made from it is called, such as "Data workspace".</summary>
    public string SingularName { get; set; } = string.Empty;

    /// <summary>Gets or sets what several are called.</summary>
    public string PluralName { get; set; } = string.Empty;

    /// <summary>Gets or sets whether it is offered to a person who makes a workspace.</summary>
    public bool IsOffered { get; set; }

    /// <summary>Gets or sets whether a request that names no template gets it. A tenant has one of its own at most.</summary>
    public bool IsDefault { get; set; }

    /// <summary>Gets or sets whether data work is developed in a workspace made from it.</summary>
    public bool HoldsDevelopmentWork { get; set; }

    /// <summary>Gets or sets whether finished data work may be promoted into one.</summary>
    public bool AcceptsPromotions { get; set; }

    /// <summary>Gets or sets the names of the types of item one may hold.</summary>
    public IList<string> ItemTypes { get; set; } = [];

    /// <summary>Gets or sets the roles one starts with, other than Owner and Steward.</summary>
    public IList<WorkspaceRoleDto> Roles { get; set; } = [];
}
