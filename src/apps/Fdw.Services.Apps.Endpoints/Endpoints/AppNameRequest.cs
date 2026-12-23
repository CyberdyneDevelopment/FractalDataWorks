namespace Fdw.Services.Apps.Endpoints;

/// <summary>A request about one app, from the route.</summary>
public sealed class AppNameRequest
{
    /// <summary>Gets or sets the app's name or its slug.</summary>
    public string Name { get; set; } = string.Empty;
}
