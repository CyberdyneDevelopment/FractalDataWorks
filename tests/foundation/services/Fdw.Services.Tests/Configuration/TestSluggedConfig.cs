using System;
using Fdw.Data;

namespace Fdw.Services.Tests.Configuration;

/// <summary>The implementation configuration of a domain whose record carries a slug: it has the slug too, as every list field is on both (FDW-9992).</summary>
[GenerateMapper]
public sealed class TestSluggedConfig : ITestDualConfigImplementationConfiguration
{
    /// <summary>Gets or sets the member's id.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Gets or sets the member's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the domain.</summary>
    public string Domain { get; set; } = string.Empty;

    /// <summary>Gets or sets the implementation.</summary>
    public string Implementation { get; set; } = "Default";

    /// <summary>Gets or sets the member's slug.</summary>
    public string Slug { get; set; } = string.Empty;
}
