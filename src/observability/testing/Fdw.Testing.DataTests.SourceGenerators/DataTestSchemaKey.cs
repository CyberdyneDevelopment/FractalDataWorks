using System.Collections.Generic;

namespace Fdw.Testing.DataTests.SourceGenerators;

/// <summary>A key a container of a configuration schema declares.</summary>
internal sealed class DataTestSchemaKey
{
    public DataTestSchemaKey(string id, string name, string type, string referencedKeyId, IReadOnlyList<string> fields)
    {
        Id = id;
        Name = name;
        Type = type;
        ReferencedKeyId = referencedKeyId;
        Fields = fields;
    }

    public string Id { get; }

    public string Name { get; }

    public string Type { get; }

    /// <summary>The id of the key it references; empty when it references none.</summary>
    public string ReferencedKeyId { get; }

    /// <summary>Its fields, in the key's order.</summary>
    public IReadOnlyList<string> Fields { get; }
}
