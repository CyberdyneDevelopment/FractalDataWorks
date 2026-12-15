using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Data.Clients.Models;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Request DTO for a data source within a data set composition.
/// Mirrors the wizard's source payload shape.
/// </summary>
public class CreateDataSetSourceRequest
{
    /// <summary>The member <see cref="Clear"/> states to clear <see cref="ContainerId"/>.</summary>
    public const string ContainerIdMember = "containerId";

    /// <summary>The member <see cref="Clear"/> states to clear <see cref="SourceDataSetId"/>.</summary>
    public const string SourceDataSetIdMember = "sourceDataSetId";

    /// <summary>The members <see cref="Clear"/> may hold: they have no empty value that could mean "clear".</summary>
    public static IReadOnlyList<string> ClearableMembers { get; } = [ContainerIdMember, SourceDataSetIdMember];

    /// <summary>Gets or sets the source name.</summary>
    public string SourceName { get; set; } = string.Empty;

    /// <summary>Gets or sets the DataStore name.</summary>
    public string? DataStoreName { get; set; }

    /// <summary>Gets or sets the connection name.</summary>
    public string? ConnectionName { get; set; }

    /// <summary>Gets or sets the connection type.</summary>
    public string? ConnectionType { get; set; }

    /// <summary>Gets or sets the path within the DataStore.</summary>
    /// <remarks>
    /// Named PathValue and not Path: a member called Path shadows <see cref="System.IO.Path"/> inside
    /// the declaring type, so <c>Path.Combine(...)</c> there resolves to this value and fails to
    /// compile in a way that reads as nonsense.
    /// </remarks>
    public string? PathValue { get; set; }

    /// <summary>Gets or sets the container name.</summary>
    public string? ContainerName { get; set; }

    /// <summary>Gets or sets whether predicate pushdown is supported.</summary>
    public bool? SupportsPredicatePushdown { get; set; }

    /// <summary>Gets or sets whether this is the primary source.</summary>
    public bool? IsPrimary { get; set; }

    /// <summary>Gets or sets the priority.</summary>
    public int? Priority { get; set; }

    /// <summary>Gets or sets the mapper type name.</summary>
    public string? MapperTypeName { get; set; }

    /// <summary>Gets or sets the source kind discriminator ('DataStore', 'DataSet', 'Calculation').</summary>
    /// <remarks>Determines whether this source is a physical DataStore, another DataSet, or a derived calculation.</remarks>
    public string? SourceKind { get; set; }

    /// <summary>Gets or sets the source DataSet identifier when SourceKind='DataSet'.</summary>
    /// <remarks>Used for compound/federated DataSet joins; null for other source kinds.</remarks>
    public Guid? SourceDataSetId { get; set; }

    /// <summary>Gets or sets the HTTP endpoint.</summary>
    public string? HttpEndpoint { get; set; }

    /// <summary>Gets or sets the HTTP method.</summary>
    public string? HttpMethod { get; set; }

    /// <summary>Gets or sets the file path.</summary>
    public string? FilePath { get; set; }

    /// <summary>Gets or sets the file format.</summary>
    public string? FileFormat { get; set; }

    /// <summary>Gets or sets the container identifier resolved from the DataStore tree picker.</summary>
    public Guid? ContainerId { get; set; }

    /// <summary>Gets or sets the field mappings this source fills.</summary>
    /// <remarks>
    /// Null means the request says nothing about mappings: an existing source keeps the mappings it
    /// has, the same way a null <c>Sources</c> leaves a data set's sources alone on update. A list,
    /// empty included, replaces them. The wire shape is the one the client payload already sends
    /// (<see cref="DataSetFieldMappingPayload"/>); before this property existed the binder dropped it,
    /// so no API call could create a mapping and nothing could be attached to one (FDW-877).
    /// </remarks>
    public IList<DataSetFieldMappingPayload>? FieldMappings { get; set; }

    /// <summary>Gets or sets the members to clear on a source the data set already has: any of <see cref="ClearableMembers"/>.</summary>
    public IList<string>? Clear { get; set; }

    /// <summary>Whether <see cref="Clear"/> states a member.</summary>
    /// <param name="member">One of <see cref="ClearableMembers"/>.</param>
    /// <returns>True when the member is to be cleared.</returns>
    public bool Clears(string member) => Clear is not null && Clear.Contains(member, StringComparer.OrdinalIgnoreCase);

    /// <summary>The clearable members this request also sends a value for.</summary>
    /// <returns>Those members.</returns>
    public IEnumerable<string> SentClearableMembers()
    {
        if (ContainerId is not null) yield return ContainerIdMember;
        if (SourceDataSetId is not null) yield return SourceDataSetIdMember;
    }
}
