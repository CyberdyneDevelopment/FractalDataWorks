using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using Fdw.Services.Workspaces;
using Fdw.Web.Endpoints.Contracts;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Detailed DTO for a data store, including paths and containers.
/// </summary>
public class DataStoreDetailResponse : ResourceDetail, IPromotedFromAnswer
{
    /// <summary>Gets or sets the human-facing display name. Falls back to Name when null.</summary>
    public string? DisplayName { get; set; }

    /// <inheritdoc />
    public WorkspacePromotedFrom? PromotedFrom { get; set; }

    /// <summary>Gets or sets whether this data store is active.</summary>
    public bool IsActive { get; set; }

    /// <summary>Gets or sets the data store type (e.g., MsSql).</summary>
    public string? StoreType { get; set; }

    /// <summary>Gets or sets the connection identifier; left out for an abstract data store, which has no connection yet (FDW-8723).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ConnectionId { get; set; }

    /// <summary>Gets or sets whether the data store is abstract: planned with its paths, containers and fields and no connection (FDW-8723).</summary>
    public bool IsAbstract { get; set; }

    /// <summary>
    /// Gets or sets the name of the backing connection. Left out (null) when the caller may not see connections
    /// or the connection is not visible to them.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ConnectionName { get; set; }

    /// <summary>Gets or sets the data store description.</summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the <c>ClassificationId</c> of the data store's data classification level; <c>NotYetClassified</c> until someone picks a level.
    /// </summary>
    public int ClassificationId { get; set; }

    /// <summary>Gets or sets a value indicating whether lineage maps draw the data store.</summary>
    public bool ShowInLineage { get; set; }

    /// <summary>Gets or sets the organizations whose members may see the store, besides the global tenant's; empty when every member of its tenant may.</summary>
    public IList<Guid> VisibleToOrganizations { get; set; } = [];

    /// <summary>Gets or sets the write mode for ETL target operations.</summary>
    public string? WriteMode { get; set; }

    /// <summary>Gets or sets the paths (schemas) belonging to this data store.</summary>
    public IList<DataStorePathResponse> Paths { get; set; } = [];

    /// <summary>Gets or sets the names of the store's working areas (FDW-6394); empty when it has none.</summary>
    public IList<string> WorkingPaths { get; set; } = [];

    /// <summary>Gets or sets the last time the DataStore schema was discovered.</summary>
    public DateTimeOffset? LastDiscoveredAt { get; set; }

    /// <summary>Gets or sets the creation timestamp.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets the last modification timestamp.</summary>
    public DateTimeOffset? ModifiedAt { get; set; }

    /// <summary>Gets or sets the user who created the record.</summary>
    public string CreatedBy { get; set; } = string.Empty;

    /// <summary>Gets or sets the user who last modified the record.</summary>
    public string ModifiedBy { get; set; } = string.Empty;

    /// <summary>Gets or sets the application user on whose behalf the record was created.</summary>
    public string CreatedOnBehalfOf { get; set; } = string.Empty;

    /// <summary>Gets or sets the application user on whose behalf the record was last modified.</summary>
    public string ModifiedOnBehalfOf { get; set; } = string.Empty;
}
