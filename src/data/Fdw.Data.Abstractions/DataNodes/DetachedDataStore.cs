using System;
using System.Collections.Generic;
using Fdw.Data.Abstractions.Logging;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.Abstractions;

/// <summary>
/// A minimal <see cref="IDataStore"/> for a detached container that is reached by direct physical
/// address (a one-off SQL query container, for example) rather than by tree navigation.
/// </summary>
/// <remarks>
/// Why: the unified Execute seam takes <see cref="IDataContainer"/>, which requires a tree
/// <see cref="IDataContainer.Parent"/>. Some containers — direct-address SQL query containers built
/// by a service handler — never participate in the DataStore→Path→Container tree, yet must still be
/// valid <see cref="IDataContainer"/> instances. This detached store/path pair supplies a structurally
/// valid (but empty) tree parent so such a container satisfies the contract without a synthetic full
/// tree. It carries no <see cref="ConnectionId"/> and no child paths.
/// </remarks>
public sealed class DetachedDataStore : IDataStore
{
    private readonly ILogger<DataContainer> _logger;

    /// <summary>Initializes a new instance of the <see cref="DetachedDataStore"/> class.</summary>
    /// <param name="name">The store name (typically the database/connection name).</param>
    /// <param name="logger">Logger for navigation diagnostics. Defaults to a null logger.</param>
    public DetachedDataStore(string name, ILogger<DataContainer>? logger = null)
    {
        Name = name;
        _logger = logger ?? NullLogger<DataContainer>.Instance;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public string? Description => null;

    /// <inheritdoc />
    public Guid? ConnectionId => null;

    /// <inheritdoc />
    /// <remarks>A detached store describes a schema walked from a live connection; the host never declares one.</remarks>
    public bool DeclaredByHost => false;

    /// <inheritdoc />
    public IReadOnlyList<IDataNodePath> Paths => [];

    /// <inheritdoc />
    public IReadOnlyList<IDataNode> Nodes => [];

    /// <inheritdoc />
    [ReturnsResultCodes(31038)]
    public Result<IDataNodePath> Path(string name)
        => Failure.From(DataNodeTreeLog<DataContainer>.RootNodeNotFound(_logger, name));

    /// <inheritdoc />
    [ReturnsResultCodes(31038)]
    public Result<IDataNode> Node(string name)
        => Failure.From(DataNodeTreeLog<DataContainer>.RootNodeNotFound(_logger, name));
}
