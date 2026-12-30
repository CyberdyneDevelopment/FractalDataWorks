using System;
using System.Text.Json;
using FastEndpoints;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Saves a definition at the organization, or at its tenant when <see cref="AtTenant"/> is set.</summary>
public class SaveDocumentDefinitionRequest : DocumentDefinitionsRequest
{
    /// <summary>Gets or sets a value indicating whether the tenant holds the definition rather than the organization.</summary>
    [QueryParam]
    public bool AtTenant { get; set; }

    /// <summary>Gets or sets the definition: the whole body of the call, shaped by its kind.</summary>
    [FromBody]
    public JsonElement Definition { get; set; }
}
