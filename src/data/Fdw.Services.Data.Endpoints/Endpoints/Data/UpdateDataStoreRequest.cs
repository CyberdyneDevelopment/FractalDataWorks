using System;
using System.Collections.Generic;
using Fdw.Services.Data.Clients.Models;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Request DTO for updating an existing data store.
/// </summary>
/// <remarks>
/// Why: Same as CreateDataStoreRequest — the UI sends ConnectionName (string), not ConnectionId (Guid).
/// The endpoint base class resolves ConnectionName → ConnectionId via IOptionsMonitor before persisting.
/// </remarks>
public class UpdateDataStoreRequest
{
    /// <summary>Gets or sets the data store name (identifier).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the updated store type (e.g., "MsSql"). Maps to Implementation on the configuration.</summary>
    public string? StoreType { get; set; }

    /// <summary>Gets or sets the updated connection name. Resolved to ConnectionId by the endpoint.</summary>
    public string? ConnectionName { get; set; }

    /// <summary>Gets or sets the updated description.</summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the <c>ClassificationId</c> of the data store's data classification level (see
    /// <c>GET /data-classifications</c>). An id that is not a level is refused. Left out, the current classification stays.
    /// </summary>
    public int? ClassificationId { get; set; }

    /// <summary>Gets or sets a value indicating whether lineage maps draw the store. Left out, it stays as it is.</summary>
    public bool? ShowInLineage { get; set; }

    /// <summary>
    /// Gets or sets the organizations whose members may see the store, besides the global tenant's. Left out, they stay as they are; an empty list lets every member
    /// of its tenant see it; organizations replace them. Each must be an organization of the store's tenant.
    /// </summary>
    public IList<Guid>? VisibleToOrganizations { get; set; }

    /// <summary>Gets or sets the updated write mode for ETL target operations.</summary>
    public string? WriteMode { get; set; }

    /// <summary>Gets or sets the updated human-facing display name.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Gets or sets the updated active state. Null means keep existing.</summary>
    public bool? IsActive { get; set; }

    /// <summary>Gets or sets the paths this store exposes, replacing the ones it has.</summary>
    /// <remarks>
    /// Why the whole collection rather than a delta: the provider's Save cascades an aggregate's
    /// children, so what is sent is what the store ends up with. A caller sending a shorter list
    /// means those paths are gone, which is the same shape the dataset update already uses for its
    /// fields and sources.
    ///
    /// Null is distinct from empty here: null leaves the existing paths alone, empty removes them.
    /// The client has sent these since it was written; the request it binds to had nowhere to put
    /// them, so they were dropped before reaching the provider.
    /// </remarks>
    public IList<DataPathRequest>? Paths { get; set; }

    /// <summary>
    /// Gets or sets the store's working areas (FDW-6394). Null means the caller said nothing and the store keeps its own; an empty list clears them; names replace them.
    /// </summary>
    public IList<string>? WorkingPaths { get; set; }
}
