using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections;

namespace Fdw.Services.Data.Builders;

/// <summary>
/// The containers of the store being built, found the two ways a foreign key can state the one it references (FDW-8880): by the id of the key it references, which
/// belongs to one container, or by the container's name, which two paths may share.
/// </summary>
internal sealed class ReferenceIndex
{
    private readonly Dictionary<Guid, ContainerAddress> _ownerOfKey = [];
    private readonly ILookup<string, ContainerAddress> _byName;

    /// <summary>Initializes a new instance of the <see cref="ReferenceIndex"/> class.</summary>
    /// <param name="built">The containers of the store, by path and name.</param>
    public ReferenceIndex(IReadOnlyDictionary<ContainerAddress, BuiltContainer> built)
    {
        foreach (var (address, container) in built)
        {
            foreach (var key in container.Config.Keys.Where(key => key.Id != Guid.Empty))
                _ownerOfKey[key.Id] = address;
        }

        _byName = built.Keys.ToLookup(address => address.Name, StringComparer.Ordinal);
    }

    /// <summary>Gets the containers a foreign key may be referencing.</summary>
    /// <param name="key">The key's configuration.</param>
    /// <returns>
    /// The one container that holds the key the foreign key's <c>ReferencedKeyId</c> states; else every container that carries the name it states, which is more than
    /// one when two paths hold it; none when it states neither, or the store holds neither.
    /// </returns>
    public IReadOnlyList<ContainerAddress> Matches(DataContainerKeyConfiguration key)
    {
        if (key.ReferencedKeyId is { } keyId && _ownerOfKey.TryGetValue(keyId, out var owner))
            return [owner];

        return string.IsNullOrEmpty(key.ReferencedContainerName) ? [] : [.. _byName[key.ReferencedContainerName!]];
    }
}
