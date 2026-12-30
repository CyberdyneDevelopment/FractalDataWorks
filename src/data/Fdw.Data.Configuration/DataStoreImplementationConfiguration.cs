using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Data;

namespace Fdw.Services.Connections;

/// <summary>
/// The DataStore implementation's own configuration.
/// </summary>
/// <remarks>
/// Every property here was on the domain record until the split. None of it is something the
/// DataStore domain could have an opinion about for every implementation of itself, which is the
/// test for whether it belongs on the implementation.
/// </remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "DataStore", ServiceType = "DataStore")]
public sealed partial class DataStoreImplementationConfiguration : IDataStoreImplementationConfiguration
{
    /// <inheritdoc/>
    public Guid Id { get; set; }

    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Name { get; set; } = string.Empty;

    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Implementation { get; set; } = string.Empty;


    /// <inheritdoc/>
    public Guid? ConnectionId { get; set; }

    /// <inheritdoc/>
    /// <remarks>Filled by the provider from the descriptions table and written there on a save (FDW-6208); never persisted on either data store table.</remarks>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets how sensitive this data is: the <c>ClassificationId</c> of a <c>DataClassifications</c>
    /// level. <c>NotYetClassified</c> until someone picks one; never empty. Maps to <c>ClassificationId</c> (FDW-938).
    /// </summary>
    public int ClassificationId { get; set; } = DataClassifications.NotYetClassified.Id;

    /// <inheritdoc/>
    public bool ShowInLineage { get; set; } = true;

    /// <inheritdoc/>
    public Guid? VisibilityGroupId { get; set; }

    /// <inheritdoc/>
    public string? WriteMode { get; set; }

    /// <inheritdoc/>
    public DateTimeOffset? LastDiscoveredAt { get; set; }

    /// <summary>
    /// Gets or sets when the store was created. Stamped from the domain row on a read and copied back to it
    /// on a save; the implementation's own table has no such column (FDW-1003).
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <inheritdoc/>
    public bool IsActive { get; set; }

    /// <summary>Gets or sets the paths (schemas) within this store, cascaded on read.</summary>
    public List<DataPathConfiguration> Paths { get; set; } = [];

    /// <inheritdoc/>
    public List<DataStoreWorkingPathConfiguration> WorkingPathRows { get; set; } = [];

    /// <inheritdoc/>
    /// <remarks>The names of <see cref="WorkingPathRows"/>; read-only, so the mapper stores no column for it.</remarks>
    public IReadOnlyList<string> WorkingPaths => [.. WorkingPathRows.Select(row => row.Name)];

    /// <summary>Gets or sets whether this is the current active version of the record.</summary>
    public bool IsCurrent { get; set; } = true;

    /// <summary>Gets or sets whether this record has been soft-deleted.</summary>
    public bool IsDeleted { get; set; }

    // ============================================================================
    // Audit
    // ============================================================================

    /// <summary>Gets or sets the original creation date from the source system (if migrated).</summary>
    public DateTimeOffset? SrcCreateDate { get; set; }

    /// <summary>Gets the timestamp when the record was created.</summary>
    public DateTimeOffset CreateDate { get; set; }

    /// <summary>Gets the database user who created the record.</summary>
    public string CreateBy { get; set; } = string.Empty;

    /// <summary>Gets the application user on whose behalf the record was created.</summary>
    public string CreateOnBehalfOf { get; set; } = string.Empty;

    /// <summary>Gets or sets the timestamp when the record was last modified.</summary>
    public DateTimeOffset ModifyDate { get; set; }

    /// <summary>Gets or sets the database user who last modified the record.</summary>
    public string ModifyBy { get; set; } = string.Empty;

    /// <summary>Gets or sets the application user on whose behalf the record was last modified.</summary>
    public string ModifyOnBehalfOf { get; set; } = string.Empty;
}
