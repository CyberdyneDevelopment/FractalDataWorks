using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>An attribute as a document type uses it, on the wire.</summary>
public sealed record DocumentTypeAttributePayload : IDocumentTypeAttribute
{
    /// <inheritdoc />
    public string AttributeCode { get; init; } = string.Empty;

    /// <inheritdoc />
    public bool Required { get; init; }

    /// <inheritdoc />
    public bool Searchable { get; init; }

    /// <summary>Copies a list of attributes.</summary>
    /// <param name="attributes">The attributes.</param>
    /// <returns>The copies.</returns>
    public static IReadOnlyList<DocumentTypeAttributePayload> From(IReadOnlyList<IDocumentTypeAttribute> attributes) =>
        attributes.Select(attribute => new DocumentTypeAttributePayload { AttributeCode = attribute.AttributeCode, Required = attribute.Required, Searchable = attribute.Searchable }).ToList();
}
