using System;
using System.Collections.Generic;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>A template a workspace is made from.</summary>
public class WorkspaceTemplateDto
{
    /// <summary>Gets or sets the template's durable id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the template's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets what one workspace made from it is called.</summary>
    public string SingularName { get; set; } = string.Empty;

    /// <summary>Gets or sets what several are called.</summary>
    public string PluralName { get; set; } = string.Empty;

    /// <summary>Gets or sets whether it is the tenant's own; false for one every tenant shares.</summary>
    public bool IsOwn { get; set; }

    /// <summary>Gets or sets whether it is offered to a person who makes a workspace.</summary>
    public bool IsOffered { get; set; }

    /// <summary>Gets or sets whether a request that names no template gets it.</summary>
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
