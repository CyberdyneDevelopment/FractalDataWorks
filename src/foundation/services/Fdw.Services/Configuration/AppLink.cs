using System;

namespace Fdw.Services.Configuration;

/// <summary>An app that a member of a domain is in (FDW-10000).</summary>
/// <param name="AppId">The app's durable id.</param>
/// <param name="App">The app's name.</param>
public sealed record AppLink(Guid AppId, string App);
