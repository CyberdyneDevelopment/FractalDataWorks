using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>An organization's definitions of one kind.</summary>
public sealed class DocumentDefinitionsResponse
{
    /// <summary>Gets or sets the kind.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets every row that bears on the organization: the platform's, its tenant's and its own.</summary>
    public IReadOnlyList<DocumentDefinitionResponse> Definitions { get; set; } = [];
}
