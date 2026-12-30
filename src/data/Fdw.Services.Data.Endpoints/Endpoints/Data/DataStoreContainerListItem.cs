using System;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// One container found in a data store, with the path it is in (FDW-1194).
/// </summary>
/// <remarks>
/// For the store's container search and for one path's containers. A container's fields and keys are not read to find
/// it, so the item carries no field count; they are read on their own route when the container is opened.
/// </remarks>
public class DataStoreContainerListItem : IDataStoreItemOwnerAnswer
{
    /// <summary>Gets or sets the container identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the container name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the container's kind (table, view, file and so on), as the store records it.</summary>
    public string? ContainerType { get; set; }

    /// <summary>Gets or sets the container's description; null when it has none (FDW-8144).</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets the <c>ClassificationId</c> of the container's data classification level.</summary>
    public int ClassificationId { get; set; }

    /// <summary>Gets or sets the identifier of the path the container is in.</summary>
    public Guid PathId { get; set; }

    /// <summary>Gets or sets the name of the path the container is in.</summary>
    public string PathName { get; set; } = string.Empty;

    /// <summary>Gets or sets the path the rows are sent to when this container is an HTTP destination (FDW-1757), or null when not stated.</summary>
    public string? WriteEndpoint { get; set; }

    /// <summary>Gets or sets the HTTP method the rows are sent with (FDW-1757), or null when not stated.</summary>
    public string? WriteMethod { get; set; }

    /// <summary>Gets or sets the content type the rows are sent as (FDW-1757), or null when not stated.</summary>
    public string? WriteContentType { get; set; }

    /// <summary>Gets or sets whether the container states paging of its own: true when it names a paging style (FDW-5562).</summary>
    public bool HasPagingOverride { get; set; }

    /// <summary>Gets or sets the paging style the container names, or null when it takes its connection's.</summary>
    public string? PagingStyle { get; set; }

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
