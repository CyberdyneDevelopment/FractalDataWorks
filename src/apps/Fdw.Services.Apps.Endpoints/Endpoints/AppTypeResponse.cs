using System.Collections.Generic;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>A type of app the platform has, with the services an app of it can be made of.</summary>
public sealed class AppTypeResponse
{
    /// <summary>Gets or sets the type's name, which an app states as its type.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the name a person sees.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Gets or sets what an app of this type is for.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets the services an app of this type can be made of.</summary>
    public IReadOnlyList<string> Services { get; set; } = [];
}
