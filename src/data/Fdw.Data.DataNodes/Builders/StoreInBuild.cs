using System;
using System.Collections.Generic;
using Fdw.Data.Abstractions;
using Fdw.Services.Data.DataNodes;

namespace Fdw.Services.Data.Builders;

/// <summary>One data store a build holds: the store being built, or another store of its connection that its foreign keys may reach (FDW-9967).</summary>
/// <param name="store">The store's node.</param>
/// <param name="built">Its containers' configurations and fields, by path and name.</param>
/// <param name="bare">Its containers' wave-A nodes, by path and name.</param>
internal sealed class StoreInBuild(
    DataStore store,
    IReadOnlyDictionary<ContainerAddress, BuiltContainer> built,
    IReadOnlyDictionary<ContainerAddress, IDataContainer> bare)
{
    /// <summary>Gets the store's node.</summary>
    public DataStore Store { get; } = store;

    /// <summary>Gets the store's containers' configurations and fields, by path and name.</summary>
    public IReadOnlyDictionary<ContainerAddress, BuiltContainer> Built { get; } = built;

    /// <summary>Gets the store's containers' wave-A nodes, by path and name.</summary>
    public IReadOnlyDictionary<ContainerAddress, IDataContainer> Bare { get; } = bare;

    /// <summary>Gets the index a foreign key's reference is found in this store with.</summary>
    public ReferenceIndex References { get; } = new(built);

    /// <summary>Tells whether two containers, of the same or of different stores of one connection, are one table: one name under one physical path.</summary>
    /// <param name="first">A container.</param>
    /// <param name="second">Another container.</param>
    /// <returns><see langword="true"/> when both have the same name and their paths state the same physical path, or neither states one and the paths share a name.</returns>
    public static bool SameTable(BuiltContainer first, BuiltContainer second)
        => string.Equals(first.Config.Name, second.Config.Name, StringComparison.Ordinal)
            && string.Equals(first.Path.PathValue, second.Path.PathValue, StringComparison.Ordinal)
            && (first.Path.PathValue.Length > 0 || string.Equals(first.Path.Name, second.Path.Name, StringComparison.Ordinal));

    /// <summary>Gets where this store holds a referenced container.</summary>
    /// <param name="match">The referenced container, in this store or in another.</param>
    /// <returns>The match's own address when it is in this store, else the address of this store's container that is the same table; <see langword="null"/> when this store holds neither.</returns>
    public ContainerAddress? Holds(ReferenceMatch match)
    {
        if (ReferenceEquals(match.Store, this))
            return match.Address;

        foreach (var (address, container) in Built)
        {
            if (SameTable(container, match.Built))
                return address;
        }

        return null;
    }
}
