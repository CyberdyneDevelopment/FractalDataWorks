using System;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// DTO representing a data container with path information included.
/// </summary>
public class DataStoreContainerWithPathDto : IDataStoreItemOwnerAnswer
{
    /// <summary>Gets or sets the container identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the data store name.</summary>
    public string DataStoreName { get; set; } = string.Empty;

    /// <summary>Gets or sets the path (schema) name.</summary>
    public string PathName { get; set; } = string.Empty;

    /// <summary>Gets or sets the container name (table/collection name).</summary>
    public string ContainerName { get; set; } = string.Empty;

    /// <summary>Gets or sets the container type (e.g., Table, View).</summary>
    public string ContainerType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the container's description (FDW-8144); null when it has none, and null on every item of a page that says it left descriptions out.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the <c>ClassificationId</c> of the container's data classification level; <c>NotYetClassified</c> until someone picks a level.
    /// </summary>
    public int ClassificationId { get; set; }

    /// <inheritdoc />
    public DataStoreItemOwnerResponse? Owner { get; set; }

    /// <inheritdoc />
    public bool MaySetOwner { get; set; }

    /// <inheritdoc />
    public bool MayReleaseOwner { get; set; }

    /// <inheritdoc />
    public bool OwnerChangeByOverride { get; set; }

    /// <inheritdoc />
    public bool OwnerChangeRecorded { get; set; }
}
