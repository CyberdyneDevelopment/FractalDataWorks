using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.DataStores;

/// <summary>
/// The data store type of an abstract data store (FDW-8723): one planned with its paths, containers and fields and no connection, so a data flow can be
/// planned before any of it is built. It is never built: its builder refuses by name (<c>DataStoreNotConnected</c>), so nothing reads or writes it. It becomes
/// real in place, under the same Id, when it is given a connection, and its store type becomes the connection's.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DataStoreTypes), OptionName)]
public sealed class AbstractDataStoreType : DataStoreTypeBase<IDataStoreImplementationConfiguration>
{
    /// <summary>The type's name, which an abstract data store's row states as its implementation.</summary>
    public const string OptionName = "Abstract";

    /// <summary>Initializes a new instance of the <see cref="AbstractDataStoreType"/> class.</summary>
    public AbstractDataStoreType() : base(
        name: OptionName,
        displayName: "Abstract DataStore",
        description: "A data store planned with its paths, containers and fields and no connection; it is read only once it is given one")
    {
    }

    /// <inheritdoc />
    public override IDataStoreBuilder SupplyBuilder(ILogger? logger = null) => new AbstractDataStoreBuilder(logger);

    /// <inheritdoc />
    /// <remarks>A plan may name any kind of container. Whether the store's real type holds each one is judged when the store is given a connection.</remarks>
    public override IReadOnlyList<string> ContainerTypeNames => [.. ContainerTypes.All().Select(type => type.Name)];

    /// <inheritdoc />
    public override bool IsAbstract => true;
}
