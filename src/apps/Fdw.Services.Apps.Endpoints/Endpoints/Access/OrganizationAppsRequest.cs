using System;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>A request about the apps of one organization (FDW-9997).</summary>
public class OrganizationAppsRequest
{
    /// <summary>Gets or sets the organization, from the route.</summary>
    public Guid OrganizationId { get; set; }
}
