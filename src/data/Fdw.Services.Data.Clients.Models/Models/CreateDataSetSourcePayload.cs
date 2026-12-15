using System;
using System.Collections.Generic;

namespace Fdw.Services.Data.Clients.Models;

/// <summary>
/// A data set source as a create or an update states it. On an update, a source the data set already has (matched by source name) keeps every
/// value the payload does not set (FDW-8005); an empty string clears a text value.
/// </summary>
public sealed class CreateDataSetSourcePayload
{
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
    /// <summary>Gets or sets whether pushdown is supported.</summary>
    public bool? SupportsPredicatePushdown { get; set; }
    /// <summary>Gets or sets whether this is the primary source.</summary>
    public bool? IsPrimary { get; set; }
    /// <summary>Gets or sets the priority.</summary>
    public int? Priority { get; set; }
    /// <summary>Gets or sets the mapper type name.</summary>
    public string? MapperTypeName { get; set; }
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
    /// <summary>
    /// Gets or sets the field mappings: left out, a source the data set already has keeps its mappings; a list, empty included, replaces them.
    /// </summary>
    public IList<DataSetFieldMappingPayload>? FieldMappings { get; set; }
    /// <summary>Gets or sets the source kind, "DataStore", "DataSet" or "Calculation"; a new source states it.</summary>
    public string? SourceKind { get; set; }
    /// <summary>Gets or sets the data set a source of kind "DataSet" reads; cleared through <see cref="Clear"/>.</summary>
    public Guid? SourceDataSetId { get; set; }
    /// <summary>Gets or sets the members to clear on a source the data set already has: "containerId", "sourceDataSetId".</summary>
    public IList<string>? Clear { get; set; }
}
