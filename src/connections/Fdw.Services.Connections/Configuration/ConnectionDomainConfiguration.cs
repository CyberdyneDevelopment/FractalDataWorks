using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Connections.Configuration;

/// <summary>
/// The connections domain's record: the four properties every domain has, and the environment a connection belongs to (FDW-8168).
/// </summary>
/// <remarks>
/// Maps to <c>conn.Connection</c> in ConfigurationDb, whose <c>Environment</c> column is the only place a connection's environment is kept: no connection type's own table
/// holds it. Reading a connection stamps it onto the connection; saving one writes it from the connection, so a list search finds a connection by it in the query on
/// this table. Before FDW-8168 the connections domain kept the plain record, and a connection's environment was written nowhere.
/// </remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public partial class ConnectionDomainConfiguration : DomainConfiguration, IOrganizationOwnedDomainConfiguration
{
    /// <summary>Gets or sets the environment the connection belongs to.</summary>
    public string? Environment { get; set; }

    /// <summary>Gets or sets the platform administrator who stated the connection's external credential reference.</summary>
    /// <remarks>Maps to <c>conn.Connection.SecretReferenceStatedBy</c>, a column of the row (FDW-9302): the one place the stamp is kept for every connection type, copied onto and from the implementation like the environment.</remarks>
    public Guid? SecretReferenceStatedBy { get; set; }

    /// <summary>Gets or sets the organization the connection belongs to; null when it belongs to the tenant as a whole (FDW-9999).</summary>
    /// <remarks>The last column of the row, copied onto and from the implementation like the environment.</remarks>
    public Guid? OrganizationId { get; set; }
}
