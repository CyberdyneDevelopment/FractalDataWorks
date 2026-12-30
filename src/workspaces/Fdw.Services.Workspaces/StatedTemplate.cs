using System.Collections.Generic;

namespace Fdw.Services.Workspaces;

/// <summary>A workspace template as a request states it.</summary>
/// <param name="Name">The template's name.</param>
/// <param name="SingularName">What one workspace made from it is called.</param>
/// <param name="PluralName">What several are called.</param>
/// <param name="IsOffered">Whether it is offered to a person who makes a workspace.</param>
/// <param name="IsDefault">Whether a request that names no template gets it.</param>
/// <param name="HoldsDevelopmentWork">Whether data work is developed in a workspace made from it.</param>
/// <param name="AcceptsPromotions">Whether finished data work may be promoted into one.</param>
/// <param name="ItemTypes">The names of the types of item one may hold.</param>
/// <param name="Roles">The roles one starts with, other than Owner and Steward.</param>
public sealed record StatedTemplate(
    string Name, string SingularName, string PluralName, bool IsOffered, bool IsDefault, bool HoldsDevelopmentWork, bool AcceptsPromotions,
    IReadOnlyList<string> ItemTypes, IReadOnlyList<StatedRole> Roles);
