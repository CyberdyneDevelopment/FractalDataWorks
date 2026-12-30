using System.Collections.Generic;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Makes an app.</summary>
public sealed class CreateAppRequest
{
    /// <summary>Gets or sets the app's name, which no other app has.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the app's slug: the name an address uses, lower-case words joined by hyphens.</summary>
    public string Slug { get; set; } = string.Empty;

    /// <summary>Gets or sets the name a person sees.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Gets or sets the app's type: one that <c>GET /app-types</c> lists.</summary>
    public string AppType { get; set; } = string.Empty;

    /// <summary>Gets or sets the services the app is made of, in order: each one the app's type offers.</summary>
    public IReadOnlyList<string> Services { get; set; } = [];
}
