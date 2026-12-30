using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A definition as a level holds it, and whether it is the one in force for the organization.</summary>
public sealed class DocumentDefinitionResponse
{
    /// <summary>Gets or sets the level that holds the row: Platform, Tenant or Organization.</summary>
    public string Level { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the row is the one in force for its code.</summary>
    public bool InForce { get; set; }

    /// <summary>Gets or sets the definition, shaped by its kind.</summary>
    public object Definition { get; set; } = new();
}
