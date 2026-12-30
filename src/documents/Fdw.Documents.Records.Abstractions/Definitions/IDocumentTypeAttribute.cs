namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>An attribute as one document type uses it (FDW-9034): the same attribute can be required for one type and optional for another.</summary>
public interface IDocumentTypeAttribute
{
    /// <summary>Gets the code of the attribute definition.</summary>
    string AttributeCode { get; }

    /// <summary>Gets whether a document of the type must carry the attribute.</summary>
    bool Required { get; }

    /// <summary>Gets whether documents of the type can be searched by the attribute.</summary>
    bool Searchable { get; }
}
