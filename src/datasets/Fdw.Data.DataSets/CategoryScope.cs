using System;
using Fdw.Data.Abstractions;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>
/// The one scope rule of a category tree (FDW-1533, FDW-9615): a category may hold a thing only when everyone who can read the thing can read the
/// category. A category under a parent, and a glossary term under its category, are judged by it, so no reader of a thing meets a category it cannot
/// read (which <c>CategoryLinks.Label</c> answers as an unsound tree).
/// </summary>
public static class CategoryScope
{
    /// <summary>Says whether everyone who can read a thing of a tenant and organisation can read the category.</summary>
    /// <param name="category">The category the thing sits under.</param>
    /// <param name="tenantId">The tenant the thing belongs to.</param>
    /// <param name="visibilityGroupId">The organisation the thing belongs to; null when it belongs to the whole tenant.</param>
    /// <returns>
    /// True when the category is shared (a shared tenant's, with no organisation), or is the thing's own tenant's and no narrower than the thing's
    /// organisation.
    /// </returns>
    public static bool Covers(CategoryNode category, Guid tenantId, Guid? visibilityGroupId)
    {
        var shared = category.VisibilityGroupId is null && category.TenantId is { } owner && SharedTenants.Shares(owner);
        var own = category.TenantId == tenantId && (category.VisibilityGroupId is null || category.VisibilityGroupId == visibilityGroupId);
        return shared || own;
    }
}
