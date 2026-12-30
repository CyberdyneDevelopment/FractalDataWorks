using System.Collections.Generic;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>Changes an app. A member the request leaves out keeps its stored value; the app's name and its type do not change.</summary>
public sealed class UpdateAppRequest
{
    /// <summary>Gets or sets the app's name or its slug, from the route.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the new slug.</summary>
    public string? Slug { get; set; }

    /// <summary>Gets or sets the new name a person sees.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Gets or sets the services the app is made of from now on, in order. It replaces the whole list.</summary>
    public IReadOnlyList<string>? Services { get; set; }
}
