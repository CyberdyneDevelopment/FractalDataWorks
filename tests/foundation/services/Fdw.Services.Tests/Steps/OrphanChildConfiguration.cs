using System;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Tests.Steps;

/// <summary>A child configuration no save command is declared for, so the list that holds it is refused at the start (ChildCommandsAtStart.feature).</summary>
[GenerateMapper]
public sealed class OrphanChildConfiguration : IGenericConfiguration
{
    /// <summary>Gets or sets the child's durable Id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the child's name.</summary>
    public string Name { get; set; } = string.Empty;
}
