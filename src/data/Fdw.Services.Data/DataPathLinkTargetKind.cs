using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.Services.Connections;

namespace Fdw.Services.Data;

/// <summary>A path of a data store a document can be linked to (FDW-8979): there when a current store holds it.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DataStoreItemLinkTargetKinds), "DataPath")]
public sealed class DataPathLinkTargetKind : DataStoreItemLinkTargetKindBase
{
    /// <summary>Initializes a new instance of the <see cref="DataPathLinkTargetKind"/> class.</summary>
    public DataPathLinkTargetKind()
        : base("DataPath")
    {
    }

    /// <inheritdoc />
    public override bool Holds(IDataStoreImplementationConfiguration store, Guid id) => store.Paths.Any(path => path.Id == id);
}
