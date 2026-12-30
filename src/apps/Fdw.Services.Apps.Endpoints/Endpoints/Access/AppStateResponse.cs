using System;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>An app with whether it is on (FDW-9996).</summary>
public sealed class AppStateResponse
{
    /// <summary>Gets or sets the app's id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the app's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the app's slug.</summary>
    public string Slug { get; set; } = string.Empty;

    /// <summary>Gets or sets the name a person sees.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the app is on.</summary>
    public bool Enabled { get; set; }

    /// <summary>Maps the state of an app.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The response.</returns>
    internal static AppStateResponse From(AppState state)
        => new() { Id = state.Id, Name = state.Name, Slug = state.Slug, DisplayName = state.DisplayName, Enabled = state.Enabled };
}
