using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Data;
using Fdw.Schema.Keys;
using Fdw.Schema.Properties;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>The Federated implementation of DataSet: sources of several stores combined by a federation strategy.</summary>
/// <remarks>
/// Maps to <c>data.FederatedDataSetConfiguration</c>, keyed to its domain row in <c>data.DataSet</c>. The data set's
/// fields, sources and key fields hang from this row through an owner column of their own; so do its
/// joins. Each kind is its own implementation (FDW-1031), so a property only
/// some kinds have is on the kinds that have it and nowhere else.
/// </remarks>
[System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed partial class FederatedDataSetConfiguration : IFederatedDataSetConfiguration
{
    /// <summary>The implementation name a Federated data set's domain row carries.</summary>
    public const string ImplementationName = "Federated";

    /// <inheritdoc/>
    /// <summary>Gets or sets the id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the domain.</summary>
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Implementation { get; set; } = string.Empty;


    /// <summary>Gets or sets the display name.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Gets or sets the abbreviation.</summary>
    public string? Abbreviation { get; set; }

    /// <summary>Gets or sets the is sortable.</summary>
    public bool IsSortable { get; set; }

    /// <summary>Gets or sets the is filterable.</summary>
    public bool IsFilterable { get; set; }

    /// <summary>Gets or sets the source data set name.</summary>
    public string? SourceDataSetName { get; set; }

    /// <summary>Gets or sets the federation strategy.</summary>
    public string? FederationStrategy { get; set; }

    /// <inheritdoc />
    /// <remarks>Saved to <c>data.DataSetFederationOption</c> through its FederatedDataSetConfigurationRowId (FDW-6901).</remarks>
    public IList<DataSetFederationOptionConfiguration> FederationOptions { get; set; } = new List<DataSetFederationOptionConfiguration>();

    /// <summary>Gets or sets the description.</summary>
    // Why [NotStored]: the text of a description is read from the descriptions table and filled in by the data set provider once for the whole read (FDW-6208); the column
    // is gone from the table, so no read selects it and no save writes it. The member stays, so every caller of Description still gets the text.
    [Fdw.Data.NotStored]
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how sensitive this data is: the <c>ClassificationId</c> of a <c>DataClassifications</c>
    /// level. <c>NotYetClassified</c> until someone picks one; never empty. Maps to <c>ClassificationId</c> (FDW-938).
    /// </summary>
    public int ClassificationId { get; set; } = DataClassifications.NotYetClassified.Id;

    /// <summary>Gets or sets the logical id of the user who created the data set; null when it has no owner (FDW-4346).</summary>
    public Guid? OwnerUserId { get; set; }

    /// <inheritdoc/>
    public Guid? OrganizationId { get; set; }

    /// <summary>Gets or sets the kind of owner, a name in the DataOptionOwnerKinds collection (FDW-8784); null when it has no owner. Set with <see cref="OwnerId"/>.</summary>
    public string? OwnerKind { get; set; }

    /// <summary>Gets or sets the logical id of the owning user, workspace or organization (FDW-8784); null when it has no owner. Set with <see cref="OwnerKind"/>.</summary>
    public Guid? OwnerId { get; set; }

    /// <summary>Gets or sets the version.</summary>
    public string Version { get; set; } = string.Empty;

    /// <inheritdoc />
    public Guid? CategoryId { get; set; }

    /// <summary>Gets or sets the record type name.</summary>
    public string RecordTypeName { get; set; } = string.Empty;

    /// <summary>Gets or sets the fields.</summary>
    public IList<DataSetFieldConfiguration> Fields { get; set; } = new List<DataSetFieldConfiguration>();

    /// <summary>Gets or sets the sources.</summary>
    public IList<DataSetSourceConfiguration> Sources { get; set; } = new List<DataSetSourceConfiguration>();

    /// <summary>Gets or sets the joins between this data set's sources, saved to <c>data.DataSetJoin</c>.</summary>
    public IList<DataSetJoinConfiguration> Joins { get; set; } = new List<DataSetJoinConfiguration>();

    /// <inheritdoc />
    /// <remarks>Maps to <c>SourceCombination</c>; no default: the owner states it (FDW-6946).</remarks>
    public string? SourceCombination { get; set; }

    /// <summary>Gets or sets the caching.</summary>
    public CachingConfiguration? Caching { get; set; }

    /// <summary>Gets or sets the filters.</summary>
    public IList<DataSetFilterConditionConfiguration> Filters { get; set; } = new List<DataSetFilterConditionConfiguration>();

    /// <summary>Gets or sets the key fields.</summary>
    public IList<DataSetKeyFieldConfiguration> KeyFields { get; set; } = new List<DataSetKeyFieldConfiguration>();

    /// <summary>Gets the durable ids of this dataset's sources.</summary>
    public IReadOnlyList<Guid> SourceIds => Sources?.Select(s => s.Id).ToList() ?? [];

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
