using System.Collections.Generic;
using System.Linq;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Data.Options;

/// <summary>
/// The kinds of owner: a user, an organization or a workspace (FDW-6454, FDW-8784). One collection serves every use; each kind states which uses it serves
/// (<see cref="IDataOptionOwnerKind.OwnsRules"/>, <see cref="IDataOptionOwnerKind.OwnsDataSets"/>), and a use reads its own kinds through
/// <see cref="ForRules"/> or <see cref="ForDataSets"/> and never the whole collection.
/// </summary>
[TypeCollection(typeof(DataOptionOwnerKindBase), typeof(IDataOptionOwnerKind), typeof(DataOptionOwnerKinds))]
public abstract partial class DataOptionOwnerKinds : TypeCollectionBase<DataOptionOwnerKindBase, IDataOptionOwnerKind>
{
    /// <summary>Gets the kinds a data configuration rule may be owned by, in the collection's order.</summary>
    /// <returns>The kinds that own rules.</returns>
    public static IReadOnlyList<IDataOptionOwnerKind> ForRules() => [.. All().Where(kind => kind.OwnsRules)];

    /// <summary>Gets the kinds a data set may be owned by, in the collection's order.</summary>
    /// <returns>The kinds that own data sets.</returns>
    public static IReadOnlyList<IDataOptionOwnerKind> ForDataSets() => [.. All().Where(kind => kind.OwnsDataSets)];
}
