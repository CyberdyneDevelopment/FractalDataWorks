namespace Fdw.Services.Apps.Endpoints;

/// <summary>A request about the apps one thing is in (FDW-10001).</summary>
public class MemberAppsRequest
{
    /// <summary>Gets or sets the thing's name, from the route.</summary>
    public string Name { get; set; } = string.Empty;
}
