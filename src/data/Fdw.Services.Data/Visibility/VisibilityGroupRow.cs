using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Data.Visibility;

/// <summary>
/// One row of <c>security.VisibilityGroup</c>: one organization of a group. A group is every current row with its <see cref="GroupId"/>; a row that carries the group in
/// its <c>VisibilityGroupId</c> is read by members of those organizations in the row's tenant (<c>security.fn_TenantFilter</c>).
/// </summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed class VisibilityGroupRow
{
    /// <summary>The group type of a row that names an organization.</summary>
    public const string OrgGroupType = "Org";

    /// <summary>Gets or sets the group this row belongs to.</summary>
    public Guid GroupId { get; set; }

    /// <summary>Gets or sets the group's type: <c>Org</c> for a group of organizations, <c>Restricted</c> for one no person reads.</summary>
    public string GroupType { get; set; } = OrgGroupType;

    /// <summary>Gets or sets the organization this row admits; null on a <c>Restricted</c> row.</summary>
    public Guid? OrgId { get; set; }

    /// <summary>Gets or sets a value indicating whether the row is current.</summary>
    public bool IsCurrent { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the row is deleted.</summary>
    public bool IsDeleted { get; set; }
}
