using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Connections;

/// <summary>The name of a <c>conn.Connection</c> row (FDW-10801).</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed partial class ConnectionNameConfiguration
{
    /// <summary>Gets or sets the Id of the connection's domain row.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the connection's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets whether this is the newest version of the row.</summary>
    public bool IsCurrent { get; set; } = true;

    /// <summary>Gets or sets whether the row has been deleted.</summary>
    public bool IsDeleted { get; set; }
}
