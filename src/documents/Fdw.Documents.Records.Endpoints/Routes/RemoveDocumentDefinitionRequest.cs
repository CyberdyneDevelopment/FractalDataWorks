using System;
using System.Text.Json;
using FastEndpoints;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Removes a definition the organization, or its tenant when <see cref="AtTenant"/> is set, holds.</summary>
public class RemoveDocumentDefinitionRequest : DocumentDefinitionsRequest
{
    /// <summary>Gets or sets the definition's public id.</summary>
    public Guid DefinitionId { get; set; }

    /// <summary>Gets or sets a value indicating whether the tenant holds the definition rather than the organization.</summary>
    [QueryParam]
    public bool AtTenant { get; set; }
}
