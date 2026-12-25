using System;
using System.Collections.Generic;
using Fdw.Services.Abstractions.Creation;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>
/// What is needed to make an organization, which a company's people call a department (FDW-1758), and what is to be made with it.
/// </summary>
/// <param name="TenantId">The tenant the organization belongs to.</param>
/// <param name="Name">The organization's display name.</param>
/// <param name="Slug">The organization's slug, unique among the organizations of the tenant.</param>
/// <param name="DefaultWorkspace">The workspace made with the organization, as its default. An organization always has one: what its people make goes there.</param>
/// <param name="IsDefault">Whether this is the tenant's default organization (FDW-3668). Only the creation of a tenant states it; the tenant has at most one.</param>
public sealed record NewOrganization(Guid TenantId, string Name, string Slug, NewOrganizationWorkspace DefaultWorkspace, bool IsDefault = false) : ICreationRequest
{
    /// <summary>Returns the id the organization is made with; <see langword="null"/> to have the writer mint one.</summary>
    public Guid? Id { get; init; }

    /// <summary>Returns the name of the organization's type. "Organization" is the type every tenant's organizations are of unless a package of the host brings another.</summary>
    public string Type { get; init; } = "Organization";

    /// <summary>Returns the id the default workspace is made with; <see langword="null"/> to have the writer mint one.</summary>
    public Guid? DefaultWorkspaceId { get; init; }

    /// <summary>Returns the first administrator to set, with the roles the organization starts with; <see langword="null"/> to set none.</summary>
    public NewOrganizationAdministrator? Administrator { get; init; }

    /// <inheritdoc/>
    public IReadOnlyList<string> Parts
        =>
        [
            OrganizationParts.DefaultWorkspace,
            .. IsDefault ? [OrganizationParts.StartingRoles] : Array.Empty<string>(),
            .. Administrator is null ? Array.Empty<string>() : [OrganizationParts.Administrator],
        ];
}
