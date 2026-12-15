using System;
using System.Text.Json;
using FastEndpoints;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A call about one kind of definition.</summary>
public class DocumentDefinitionsRequest : DocumentRecordsRequest
{
    /// <summary>Gets or sets the kind, one of <c>DefinitionKinds</c>.</summary>
    public string Kind { get; set; } = string.Empty;
}
