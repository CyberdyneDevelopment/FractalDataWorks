using System;
using System.Collections.Generic;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Tests.Steps;

/// <summary>An implementation configuration with one child list whose type has no save command (ChildCommandsAtStart.feature).</summary>
[GenerateMapper]
public sealed class OrphanListConfiguration : IImplementationConfiguration
{
    /// <summary>Gets or sets the configuration's durable Id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the configuration's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the domain the configuration belongs to.</summary>
    public string Domain { get; set; } = string.Empty;

    /// <summary>Gets or sets the implementation the configuration is.</summary>
    public string Implementation { get; set; } = string.Empty;

    /// <summary>Gets or sets the children no save command is declared for.</summary>
    public IList<OrphanChildConfiguration> Orphans { get; set; } = [];
}
