using System;

namespace Fdw.Services.Apps;

/// <summary>Whether a tenant or an organization has an app (FDW-9996, FDW-9997).</summary>
/// <param name="Id">The app's id.</param>
/// <param name="Name">The app's name.</param>
/// <param name="Slug">The app's slug.</param>
/// <param name="DisplayName">The name a person sees.</param>
/// <param name="Enabled">True when the app is on.</param>
public sealed record AppState(Guid Id, string Name, string Slug, string DisplayName, bool Enabled);
