using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Fdw.Testing.DataTests.SourceGenerators;

/// <summary>
/// The containers of a <c>configurationSchema.json</c>. Every entry that is not complete is a problem; nothing missing is guessed.
/// </summary>
/// <remarks>
/// Why the JSON is read as XML: <see cref="JsonReaderWriterFactory"/> is part of .NET Standard, so the generator loads no JSON package in the compiler.
/// </remarks>
internal sealed class DataTestSchema
{
    private static readonly char[] NotInAName = ['"', '\r', '\n', '/', ','];

    private readonly List<DataTestSchemaContainer> _containers = [];
    private readonly List<DataTestSchemaProblem> _problems = [];
    private readonly Dictionary<string, (DataTestSchemaContainer Container, DataTestSchemaKey Key)> _keys = new(StringComparer.OrdinalIgnoreCase);

    private DataTestSchema() { }

    public IReadOnlyList<DataTestSchemaContainer> Containers => _containers;

    public IReadOnlyList<DataTestSchemaProblem> Problems => _problems;

    /// <summary>Reads a schema.</summary>
    /// <param name="text">The file's text.</param>
    /// <returns>Its containers, or the problems that stop their tests.</returns>
    /// <exception cref="FormatException">The text is not a configuration schema.</exception>
    /// <exception cref="XmlException">The text is not JSON.</exception>
    public static DataTestSchema Read(string text)
    {
        using var reader = JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(text), XmlDictionaryReaderQuotas.Max);
        var stores = Member(XElement.Load(reader), "ConfigurationSchema") is { } root ? Member(root, "DataStores") : null;
        if (stores is null) throw new FormatException("it holds no ConfigurationSchema with DataStores");

        var schema = new DataTestSchema();
        foreach (var store in stores.Elements())
            schema.ReadStore(store);
        foreach (var container in schema._containers)
            schema.CheckKeys(container);
        return schema;
    }

    /// <summary>The key with an id, and the container that declares it. Every reference of a schema with no problems has one.</summary>
    public (DataTestSchemaContainer Container, DataTestSchemaKey Key) Referenced(DataTestSchemaKey key) => _keys[key.ReferencedKeyId];

    private void ReadStore(XElement store)
    {
        var storeName = Name(store, "a data store");
        foreach (var path in Items(store, "Paths"))
        {
            var pathName = Name(path, $"a path of the data store '{storeName}'");
            foreach (var container in Items(path, "Containers"))
                ReadContainer(storeName, pathName, container);
        }
    }

    private void ReadContainer(string store, string path, XElement container)
    {
        var name = Name(container, $"a container of '{store}/{path}'");
        var entry = $"the container '{store}/{path}/{name}'";
        var fields = new List<string>();
        var required = new List<string>();
        foreach (var field in Items(container, "Fields"))
        {
            var fieldName = Name(field, "a field of " + entry);
            fields.Add(fieldName);
            if (!bool.TryParse(Text(field, "IsNullable"), out var isNullable))
                Problem($"the field '{fieldName}' of {entry}", "does not say whether it is nullable (IsNullable)");
            else if (!isNullable)
                required.Add(fieldName);
        }

        var keys = Items(container, "Keys").Select(key => ReadKey(key, entry, fields)).ToList();
        var read = new DataTestSchemaContainer(store, path, name, fields, required, keys);
        _containers.Add(read);
        foreach (var key in keys.Where(key => key.Id.Length > 0))
        {
            if (_keys.ContainsKey(key.Id))
                Problem($"the key '{key.Name}' of {entry}", $"has the id {key.Id}, which another key has too");
            else
                _keys.Add(key.Id, (read, key));
        }
    }

    private DataTestSchemaKey ReadKey(XElement key, string container, List<string> declared)
    {
        var name = Name(key, "a key of " + container);
        var entry = $"the key '{name}' of {container}";
        var id = Text(key, "Id");
        if (id.Length == 0) Problem(entry, "has no Id");
        var type = Text(key, "TypeId");
        if (type.Length == 0) Problem(entry, "has no TypeId");

        var fields = new List<(int Ordinal, string Name)>();
        foreach (var field in Items(key, "KeyFields"))
        {
            var fieldName = Name(field, "a field of " + entry);
            if (!int.TryParse(Text(field, "Ordinal"), NumberStyles.None, CultureInfo.InvariantCulture, out var ordinal))
                Problem(entry, $"has the field '{fieldName}' with no Ordinal");
            if (!declared.Contains(fieldName, StringComparer.OrdinalIgnoreCase))
                Problem(entry, $"has the field '{fieldName}', which the container does not declare");
            fields.Add((ordinal, fieldName));
        }

        if (fields.Count == 0) Problem(entry, "has no KeyFields");
        return new DataTestSchemaKey(id, name, type, Text(key, "ReferencedKeyId"), [.. fields.OrderBy(field => field.Ordinal).Select(field => field.Name)]);
    }

    // Asked once every container is read: a key can reference one declared after it.
    private void CheckKeys(DataTestSchemaContainer container)
    {
        foreach (var key in container.Keys.Where(key => key.Type.Length > 0))
        {
            var entry = $"the key '{key.Name}' of the container '{container.Address}'";
            if (!DataTestSchemaKeyRules.Knows(key.Type))
                Problem(entry, $"is of type '{key.Type}', for which no test is known");
            else if (key.ReferencedKeyId.Length == 0 && DataTestSchemaKeyRules.MustReference(key.Type))
                Problem(entry, $"is of type '{key.Type}' and has no ReferencedKeyId");
            else if (DataTestSchemaKeyRules.IsReference(key) && !_keys.ContainsKey(key.ReferencedKeyId))
                Problem(entry, $"references the key {key.ReferencedKeyId}, which is not in the file");
            else if (DataTestSchemaKeyRules.IsReference(key) && Referenced(key).Key.Fields.Count != key.Fields.Count)
                Problem(entry, $"has {key.Fields.Count} field(s), and the key '{Referenced(key).Key.Name}' it references has {Referenced(key).Key.Fields.Count}");
        }
    }

    // A name is written in a step between double quotes, an address with slashes and fields with commas.
    private string Name(XElement owner, string entry)
    {
        var name = Text(owner, "Name");
        if (name.Length == 0)
            Problem(entry, "has no Name");
        else if (name.IndexOfAny(NotInAName) >= 0)
            Problem($"{entry}, '{name}',", "has a double quote, a slash, a comma or a line break in its Name, which a step cannot hold");
        return name;
    }

    private void Problem(string entry, string reason) => _problems.Add(new DataTestSchemaProblem(entry, reason));

    private static XElement? Member(XElement owner, string name)
        => owner.Elements().FirstOrDefault(member => string.Equals(member.Name.LocalName, name, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<XElement> Items(XElement owner, string name) => Member(owner, name)?.Elements() ?? [];

    private static string Text(XElement owner, string name) => Member(owner, name)?.Value.Trim() ?? string.Empty;
}
