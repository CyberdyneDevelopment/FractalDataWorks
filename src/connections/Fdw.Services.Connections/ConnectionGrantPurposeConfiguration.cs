using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Connections;

/// <summary>The part of a <c>tenant.ConnectionGrantConfiguration</c> row that says what a connection is granted for (FDW-10801).</summary>
/// <remarks>Read only, across tenants: a connection granted to one tenant is granted for its purpose to every reader of it.</remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed partial class ConnectionGrantPurposeConfiguration
{
    /// <summary>Gets or sets the granted connection's name.</summary>
    public string ConnectionName { get; set; } = string.Empty;

    /// <summary>Gets or sets the purpose.</summary>
    public string Purpose { get; set; } = string.Empty;

    /// <summary>Gets or sets whether this is the newest version of the row.</summary>
    public bool IsCurrent { get; set; } = true;

    /// <summary>Gets or sets whether the row has been deleted.</summary>
    public bool IsDeleted { get; set; }
}
