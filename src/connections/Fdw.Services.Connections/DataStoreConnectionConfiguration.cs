using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Services.Connections;

/// <summary>The part of a <c>data.DataStore</c> row that says which connection serves the store and which tenant owns it (FDW-10819).</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed partial class DataStoreConnectionConfiguration
{
    /// <summary>Gets or sets the Id of the data store.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the data store's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the Id of the store's connection; null for an abstract data store.</summary>
    public Guid? ConnectionId { get; set; }

    /// <summary>Gets or sets the tenant that owns the store.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets whether this is the newest version of the row.</summary>
    public bool IsCurrent { get; set; } = true;

    /// <summary>Gets or sets whether the row has been deleted.</summary>
    public bool IsDeleted { get; set; }
}
