using System;
using Fdw.Services.Connections.Abstractions;
using Fdw.Web.Endpoints.Contracts;

namespace Fdw.Services.Connections.Endpoints;

/// <summary>
/// Summary DTO for a connection, used in list views.
/// </summary>
public class ConnectionSummaryDto : ResourceSummary
{
    /// <summary>Gets or sets the unique identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the connection type name.</summary>
    public required string ConnectionType { get; set; }

    /// <summary>Gets or sets the organization the connection belongs to; null when it belongs to its tenant as a whole (FDW-10001).</summary>
    public Guid? OrganizationId { get; set; }

    /// <summary>Gets or sets the timestamp of the last connection test, or null if never tested.</summary>
    public DateTimeOffset? LastTestedAt { get; set; }

    /// <summary>Gets or sets whether the last connection test succeeded, false if it failed, or null if never tested.</summary>
    public bool? LastTestSuccess { get; set; }

    /// <summary>Gets or sets the state of the connection when it is disabled: since when, why and by whom (FDW-4290). Null when it is not disabled.</summary>
    public ConnectionDisabledDto? Disabled { get; set; }

    /// <summary>
    /// Gets or sets the schema discovery option the connection uses. A client asks whether to discover
    /// only when it discovers (<see cref="SchemaDiscoveryTypeInfo.DiscoversSchema"/>).
    /// </summary>
    public required SchemaDiscoveryTypeInfo SchemaDiscovery { get; set; }
}
