using System.Collections.Generic;

namespace Fdw.Testing.DataTests.SourceGenerators;

/// <summary>A container of a configuration schema, with what its tests read.</summary>
internal sealed class DataTestSchemaContainer
{
    public DataTestSchemaContainer(
        string dataStore, string path, string name, IReadOnlyList<string> fields, IReadOnlyList<string> requiredFields, IReadOnlyList<DataTestSchemaKey> keys)
    {
        Name = name;
        Address = string.Concat(dataStore, "/", path, "/", name);
        Fields = fields;
        RequiredFields = requiredFields;
        Keys = keys;
    }

    public string Name { get; }

    /// <summary>The container as a step writes it: store/path/container.</summary>
    public string Address { get; }

    public IReadOnlyList<string> Fields { get; }

    /// <summary>The fields that are not nullable.</summary>
    public IReadOnlyList<string> RequiredFields { get; }

    public IReadOnlyList<DataTestSchemaKey> Keys { get; }
}
