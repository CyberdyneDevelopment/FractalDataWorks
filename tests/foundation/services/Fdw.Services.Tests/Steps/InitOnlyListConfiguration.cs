using System;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Tests.Steps;

/// <summary>An implementation configuration whose list field is init-only, so a read cannot set it from the domain row (InitOnlyAtStart.feature, FDW-8590).</summary>
[GenerateMapper]
public sealed class InitOnlyListConfiguration : IImplementationConfiguration
{
    /// <summary>Gets or sets the configuration's durable Id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the configuration's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the domain the configuration belongs to.</summary>
    public string Domain { get; set; } = string.Empty;

    /// <summary>Gets or sets the implementation the configuration is.</summary>
    public string Implementation { get; set; } = string.Empty;

    /// <summary>Gets the field the domain row lists; init-only, which a read cannot set.</summary>
    public string Tier { get; init; } = string.Empty;
}
