using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections;

namespace Fdw.Services.Data.Builders;

/// <summary>
/// The containers of one data store, found by the id of the key a foreign key references, which belongs to one container (FDW-9984). No name is matched.
/// </summary>
internal sealed class ReferenceIndex
{
    private readonly Dictionary<Guid, ContainerAddress> _ownerOfKey = [];

    /// <summary>Initializes a new instance of the <see cref="ReferenceIndex"/> class.</summary>
    /// <param name="built">The containers of the store, by path and name.</param>
    public ReferenceIndex(IReadOnlyDictionary<ContainerAddress, BuiltContainer> built)
    {
        foreach (var (address, container) in built)
        {
            foreach (var key in container.Config.Keys.Where(key => key.Id != Guid.Empty))
                _ownerOfKey[key.Id] = address;
        }
    }

    /// <summary>Gets the container of the store that holds the key a foreign key's <c>ReferencedKeyId</c> states.</summary>
    /// <param name="key">The foreign key's configuration.</param>
    /// <returns>The container, or <see langword="null"/> when the foreign key states no key id or the store holds no key with it.</returns>
    public ContainerAddress? KeyOwner(DataContainerKeyConfiguration key)
        => key.ReferencedKeyId is { } keyId && _ownerOfKey.TryGetValue(keyId, out var owner) ? owner : null;
}
