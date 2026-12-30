namespace Fdw.Services.Apps.Endpoints;

/// <summary>Switches an app on or off for an organization (FDW-9997).</summary>
public sealed class SetOrganizationAppRequest : OrganizationAppsRequest
{
    /// <summary>Gets or sets the app's name or its slug, from the route.</summary>
    public string App { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the organization has the app from now on. A request that does not state it is refused.</summary>
    public bool? Enabled { get; set; }
}
