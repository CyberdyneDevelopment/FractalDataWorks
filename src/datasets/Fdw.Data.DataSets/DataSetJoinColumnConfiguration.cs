using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>
/// One pair of fields a data set's join matches: a field of the join's left source and a field of its right source (FDW-6808). Maps to
/// the <c>data.DataSetJoinColumn</c> table in ConfigurationDb.
/// </summary>
/// <remarks>
/// <para>
/// A composed child of <see cref="DataSetJoinConfiguration"/>, saved, loaded and retired with it through
/// <c>DataSetJoinColumnConfigurationCommand</c>. The row's link to its join (<c>DataSetJoinRowId</c>) is filled by the provider from the
/// foreign key its container lists, so it is not a property here.
/// </para>
/// <para>
/// A pair states no source of its own: <see cref="LeftFieldName"/> is a logical field of the join's
/// <see cref="DataSetJoinConfiguration.LeftSourceName"/> and <see cref="RightFieldName"/> one of its
/// <see cref="DataSetJoinConfiguration.RightSourceName"/>.
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "DataSetJoinColumn")]
public sealed partial class DataSetJoinColumnConfiguration : IGenericConfiguration
{
    /// <summary>Gets or sets the logical identifier for this pair.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name (computed; not a persisted column).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the logical field name on the join's left source.</summary>
    public string LeftFieldName { get; set; } = string.Empty;

    /// <summary>Gets or sets the logical field name on the join's right source.</summary>
    public string RightFieldName { get; set; } = string.Empty;

    /// <summary>Gets or sets the pair's position within its join. Unique per join.</summary>
    public int Ordinal { get; set; }

    /// <summary>Gets or sets whether this is the current active version of the record.</summary>
    public bool IsCurrent { get; set; } = true;

    /// <summary>Gets or sets whether this record has been soft-deleted.</summary>
    public bool IsDeleted { get; set; }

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
