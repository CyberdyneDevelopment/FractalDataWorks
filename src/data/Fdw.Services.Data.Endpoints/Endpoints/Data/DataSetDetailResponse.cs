using System;
using System.Collections.Generic;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Web.Endpoints.Contracts;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Workspaces;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Detailed DTO for a data set, including fields, keys, and sources.
/// </summary>
public class DataSetDetailResponse : ResourceDetail, IPromotedFromAnswer
{
    /// <summary>Gets or sets what the name is: <c>DataSet</c>, or the kind of variation (<c>DataView</c> for a saved view).</summary>
    public string Kind { get; set; } = ResolvedDataSet.DataSetKind;

    /// <inheritdoc />
    public WorkspacePromotedFrom? PromotedFrom { get; set; }

    /// <summary>Gets or sets the name of the thing it varies directly (the parent view, else the data set); null for a data set.</summary>
    public string? ParentName { get; set; }

    /// <summary>Gets or sets the human-facing display name. Falls back to Name when null.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Gets or sets the short abbreviation for compact UI contexts.</summary>
    public string? Abbreviation { get; set; }

    /// <summary>Gets or sets the data set description.</summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the <c>ClassificationId</c> of the data set's data classification level; <c>NotYetClassified</c> until someone picks a level.
    /// </summary>
    public int ClassificationId { get; set; }

    /// <summary>Gets or sets the data set version.</summary>
    public string? Version { get; set; }

    /// <summary>Gets or sets the name of the category the data set sits under; null when it sits under none.</summary>
    public string? Category { get; set; }

    /// <summary>Gets or sets the display names from the top of the category tree down to the data set's category, joined by " / "; null when it sits under none.</summary>
    public string? CategoryPath { get; set; }

    /// <summary>
    /// Gets or sets the dataset strategy discriminator: "Simple", "Compound", "Federated" or "Variation"
    /// (a registered <c>DataSetTypes</c> member).
    /// </summary>
    public string? Implementation { get; set; }

    /// <summary>
    /// Gets or sets the federation strategy used to combine sources for a Federated dataset (a
    /// registered <c>FederationStrategies</c> member). Null for Standard and Compound datasets.
    /// </summary>
    public string? FederationStrategy { get; set; }

    /// <summary>Gets or sets how the data set's sources combine, "Join" or "Union" (FDW-6946); null when it has one source or is not a Compound or Federated data set.</summary>
    public string? SourceCombination { get; set; }

    /// <summary>Gets or sets a Federated data set's own federation option values (FDW-6901); empty for another kind or none stated.</summary>
    public IList<DataSetFederationOptionPayload> FederationOptions { get; set; } = [];

    /// <summary>Gets or sets what kind of variation this data set is: "Scoped" (a workspace owns it) or "DataView" (a user does); null for a data set that is not a variation.</summary>
    public string? VariationKind { get; set; }

    /// <summary>Gets or sets the logical id of the root data set a variation varies; null for a data set that is not a variation.</summary>
    public Guid? BaseDataSetId { get; set; }

    /// <summary>Gets or sets the logical id of the view a variation narrows, or null when it varies the data set itself or is not a variation.</summary>
    public Guid? ParentVariationId { get; set; }

    /// <summary>Gets or sets the logical id of the workspace that owns a Scoped variation; null otherwise.</summary>
    public Guid? OwnerWorkspaceId { get; set; }

    /// <summary>
    /// Gets or sets the logical id of the user who owns the data set: its creator, or the owner of a data view. Null when it has no owner (made before owners existed): the list shows it as Unowned.
    /// </summary>
    public Guid? OwnerUserId { get; set; }

    /// <summary>
    /// Gets or sets who owns the data set as a kind and an id (FDW-8784): User, Workspace or Organization. Null when it has no owner. <see cref="OwnerUserId"/> and <see cref="OwnerWorkspaceId"/> stay as they are
    /// and answer the same owner when its kind is User or Workspace.
    /// </summary>
    public DataSetOwnerPayload? Owner { get; set; }

    /// <summary>Gets or sets a variation's stored filter tree, in the body shape of the data route's filter; null when it has none or is not a variation.</summary>
    public string? VariationFilters { get; set; }

    /// <summary>Gets or sets the name of the source dataset this Compound dataset is derived from.</summary>
    public string? SourceDataSetName { get; set; }

    /// <summary>Gets or sets the fully qualified record type name.</summary>
    public string? RecordTypeName { get; set; }

    /// <summary>Gets or sets the collection of field definitions.</summary>
    public IList<DataSetFieldPayload> Fields { get; set; } = [];

    /// <summary>Gets or sets every key of the data set with its type, in key order.</summary>
    public IList<DataSetKeyFieldPayload> KeyFields { get; set; } = [];

    /// <summary>Gets or sets the surrogate key field names.</summary>
    public IList<string> SurrogateKeyFields { get; set; } = [];

    /// <summary>Gets or sets the natural key field names.</summary>
    public IList<string> NaturalKeyFields { get; set; } = [];

    /// <summary>Gets or sets the collection of data sources.</summary>
    public IList<DataSetSourcePayload> Sources { get; set; } = [];

    /// <summary>Gets or sets the stored filter conditions applied when querying this DataSet.</summary>
    public IList<DataSetFilterConditionPayload> Filters { get; set; } = [];

    /// <summary>Gets or sets the join definitions composing this DataSet's sources.</summary>
    public IList<DataSetJoinPayload> Joins { get; set; } = [];

    /// <summary>Gets or sets the caching policy for this DataSet, or <c>null</c> when not configured.</summary>
    public DataSetCachingPayload? Caching { get; set; }

    /// <summary>Gets or sets the aggregate measure definitions composed on this DataSet.</summary>
    public IList<DataSetAggregateDto> Aggregates { get; set; } = [];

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
