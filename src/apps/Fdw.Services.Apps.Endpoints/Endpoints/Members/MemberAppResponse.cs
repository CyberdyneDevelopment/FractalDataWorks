using System;
using Fdw.Services.Configuration;

namespace Fdw.Services.Apps.Endpoints;

/// <summary>An app that a thing is in (FDW-10001).</summary>
public sealed class MemberAppResponse
{
    /// <summary>Gets or sets the app's id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the app's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Maps the link of a thing to an app.</summary>
    /// <param name="link">The link.</param>
    /// <returns>The response.</returns>
    internal static MemberAppResponse From(AppLink link) => new() { Id = link.AppId, Name = link.App };
}
