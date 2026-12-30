using System;
using System.Collections.Generic;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>An app as the API returns it.</summary>
public sealed class AppResponse
{
    /// <summary>Gets or sets the app's id, which stays the same when the app changes.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the app's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the app's slug: the name an address uses.</summary>
    public string Slug { get; set; } = string.Empty;

    /// <summary>Gets or sets the name a person sees.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Gets or sets the app's type.</summary>
    public string AppType { get; set; } = string.Empty;

    /// <summary>Gets or sets the services the app is made of, in order.</summary>
    public IReadOnlyList<string> Services { get; set; } = [];
}
