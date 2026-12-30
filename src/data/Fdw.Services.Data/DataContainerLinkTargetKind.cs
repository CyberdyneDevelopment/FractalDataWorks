using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.Services.Connections;

namespace Fdw.Services.Data;

/// <summary>A container of a data store a document can be linked to (FDW-8979): there when a current store holds it.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DataStoreItemLinkTargetKinds), "DataContainer")]
public sealed class DataContainerLinkTargetKind : DataStoreItemLinkTargetKindBase
{
    /// <summary>Initializes a new instance of the <see cref="DataContainerLinkTargetKind"/> class.</summary>
    public DataContainerLinkTargetKind()
        : base("DataContainer")
    {
    }

    /// <inheritdoc />
    public override bool Holds(IDataStoreImplementationConfiguration store, Guid id) => store.Paths.Any(path => path.Containers.Any(container => container.Id == id));
}
