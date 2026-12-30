using System;
using System.Collections.Generic;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Request DTO for one key (PrimaryKey, Surrogate, Natural, Foreign) on a container being created.
/// </summary>
public class CreateDataStoreContainerKeyRequest
{
    /// <summary>
    /// Gets or sets the key's id, chosen by the caller, so a Foreign key of the same request or of a later one can cite it. A key without one is refused (FDW-9984).
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the key name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the KeyTypes option name (e.g., "PrimaryKey", "Foreign", "Surrogate", "Natural").</summary>
    public string TypeId { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional key description.</summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the id of the key a Foreign key references; the key belongs to one container, so this says the container too. A Foreign key without it, or with an
    /// id no key of the DataStore holds, is refused. Null for a non-referencing key (FDW-9984).
    /// </summary>
    public Guid? ReferencedKeyId { get; set; }

    /// <summary>Gets or sets the fields that participate in this key.</summary>
    public IList<CreateDataStoreContainerKeyFieldRequest> KeyFields { get; set; } = [];
}
