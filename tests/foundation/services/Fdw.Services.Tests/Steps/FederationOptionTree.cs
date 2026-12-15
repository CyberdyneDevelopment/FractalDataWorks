using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Configuration;
using Moq;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// The configuration store FederationOptions.feature saves into: the data set domain container and the containers of every child list a saved
/// implementation can meet, each with the keys ConfigurationDb's data.* tables declare (a Physical RowId, a Logical Id and, on a child, a Foreign key
/// [Owner]RowId to the RowId of each container that owns it).
/// </summary>
/// <remarks>
/// Why the child containers are found by walking the generated mappers: they are the lists the cascade walks, so the store holds a container for
/// each and the test reads a save the way a host does. A child list whose type has no save command gets no container: the cascade refuses it before
/// it looks for one, which is the fault FDW-8295 is about.
/// </remarks>
internal static class FederationOptionTree
{
    internal const string StoreName = "PlatformConfiguration";
    internal const string PathName = "data";
    internal const string DomainContainer = "DataSet";
    internal const string RowIdColumn = "RowId";
    internal const string IdColumn = "Id";

    /// <summary>Builds the store for the implementation types given, each held in a container of its own type name under the domain container.</summary>
    /// <param name="implementations">The implementation configuration types the store keeps.</param>
    /// <returns>The store.</returns>
    internal static IDataStore Build(params Type[] implementations)
    {
        var owners = new Dictionary<string, List<string>>(StringComparer.Ordinal) { [DomainContainer] = [] };
        foreach (var implementation in implementations)
        {
            owners[implementation.Name] = [DomainContainer];
            Declare(implementation, implementation.Name, owners);
        }

        var containers = owners.Keys.ToDictionary(name => name, _ => new Mock<IDataContainer>(), StringComparer.Ordinal);
        var keys = owners.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<IContainerKey>)
            [
                Key("Physical", RowIdColumn, null),
                Key("Logical", IdColumn, null),
                .. pair.Value.Select(owner => Key("Foreign", owner + RowIdColumn, containers[owner].Object)),
            ],
            StringComparer.Ordinal);

        return Store(containers, keys);
    }

    // Each child list of the owner type, by the container its save command declares, and the lists of that child in turn.
    private static void Declare(Type owner, string ownerContainer, Dictionary<string, List<string>> owners)
    {
        foreach (var child in PocoMapperCollection.ByName(owner.Name).CascadeChildren.Where(child => !ConfigurationTrees.IsTree(child, owner)))
        {
            if (ContainerOf(child) is not { } name)
                continue;

            var known = owners.TryGetValue(name, out var held);
            if (!known || held is null)
            {
                held = [];
                owners[name] = held;
            }

            held.Add(ownerContainer);
            if (!known && !child.IsPropertyCollection)
                Declare(child.ChildType, name, owners);
        }
    }

    // A name/value list's table is the one it declares; a typed list's is the one its save command declares, and a list with no command has none.
    private static string? ContainerOf(IChildCascadeDescriptor child)
    {
        if (child.IsPropertyCollection)
            return string.IsNullOrEmpty(child.ChildContainerName) ? null : child.ChildContainerName;

        return ConfigurationCommands.All().FirstOrDefault(command => command.ConfigType == child.ChildType)?.ContainerName;
    }

    private static IDataStore Store(Dictionary<string, Mock<IDataContainer>> containers, Dictionary<string, IReadOnlyList<IContainerKey>> keys)
    {
        var all = containers.Values.Select(container => container.Object).ToList();
        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Name).Returns(PathName);
        path.Setup(p => p.Containers).Returns(all);
        path.Setup(p => p.Container(It.IsAny<string>())).Returns((string name) =>
            containers.TryGetValue(name, out var found)
                ? GenericResult<IDataContainer>.Success(found.Object)
                : GenericResult<IDataContainer>.Failure(new GenericMessage($"The store declares no container '{name}'.")));

        foreach (var (name, container) in containers)
        {
            container.Setup(c => c.Name).Returns(name);
            container.Setup(c => c.Keys).Returns(keys[name]);
            container.Setup(c => c.Nodes).Returns([]);
            container.Setup(c => c.Parent).Returns(path.Object);
            IReadOnlyList<ReferencingKeyBinding> referencing =
            [
                .. containers.SelectMany(child => keys[child.Key]
                    .Where(key => ReferenceEquals(key.ReferencedContainer, container.Object))
                    .Select(key => new ReferencingKeyBinding(key, child.Value.Object))),
            ];
            container.Setup(c => c.ReferencingKeys).Returns(GenericResult<IReadOnlyList<ReferencingKeyBinding>>.Success(referencing));
        }

        var store = new Mock<IDataStore>();
        store.Setup(s => s.Name).Returns(StoreName);
        store.Setup(s => s.Paths).Returns([path.Object]);
        store.Setup(s => s.Path(It.IsAny<string>())).Returns((string name) =>
            string.Equals(name, PathName, StringComparison.Ordinal)
                ? GenericResult<IDataNodePath>.Success(path.Object)
                : GenericResult<IDataNodePath>.Failure(new GenericMessage($"The store declares no path '{name}'.")));
        return store.Object;
    }

    // A Foreign key holds its owner's Physical key (RowId), as every data.* child table does.
    private static IContainerKey Key(string keyType, string column, IDataContainer? referenced)
    {
        var local = new Mock<IDataField>();
        local.Setup(f => f.Name).Returns(column);
        var keyField = new Mock<IContainerKeyField>();
        keyField.Setup(k => k.LocalField).Returns(local.Object);
        if (referenced is not null)
        {
            var referencedField = new Mock<IDataField>();
            referencedField.Setup(f => f.Name).Returns(RowIdColumn);
            keyField.Setup(k => k.ReferencedField).Returns(referencedField.Object);
        }

        KeyTypeBase type = keyType switch
        {
            "Physical" => new PhysicalKeyType(),
            "Logical" => new LogicalKeyType(),
            "Foreign" => new ForeignKeyType(),
            _ => throw new ArgumentOutOfRangeException(nameof(keyType), keyType, "unsupported key type in test"),
        };
        var key = new Mock<IContainerKey>();
        key.Setup(k => k.KeyType).Returns(type);
        key.Setup(k => k.KeyName).Returns($"{keyType}_{column}");
        key.Setup(k => k.KeyFields).Returns([keyField.Object]);
        key.Setup(k => k.ReferencedContainer).Returns(referenced);
        return key.Object;
    }
}
