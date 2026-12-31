using System;
using System.Collections.Generic;
using Fdw.Data.Abstractions.Logging;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.Abstractions;

/// <summary>
/// Concrete generic composite over a set of root <see cref="IDataNode"/>s. Indexes the roots by name
/// for O(1) <see cref="Node(string)"/> lookup. Specializations close <typeparamref name="TRoot"/>
/// (for example <see cref="DataStoreTree"/>).
/// </summary>
/// <typeparam name="TRoot">The root node kind held by this tree.</typeparam>
public class DataNodeTree<TRoot> : IDataNodeTree<TRoot>
    where TRoot : IDataNode
{
    private readonly ILogger<DataNodeTree<TRoot>> _logger;
    private readonly Dictionary<string, TRoot> _index;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataNodeTree{TRoot}"/> class.
    /// </summary>
    /// <param name="roots">The root nodes of this tree.</param>
    /// <param name="logger">Logger for navigation diagnostics. Defaults to <see cref="NullLogger.Instance"/>.</param>
    public DataNodeTree(IReadOnlyList<TRoot> roots, ILogger<DataNodeTree<TRoot>>? logger = null)
    {
        Roots = roots;
        _logger = logger ?? NullLogger<DataNodeTree<TRoot>>.Instance;

        _index = new Dictionary<string, TRoot>(StringComparer.Ordinal);
        for (var i = 0; i < roots.Count; i++)
        {
            _index[roots[i].Name] = roots[i];
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<TRoot> Roots { get; }

    /// <inheritdoc />
    [ReturnsResultCodes(31038)]
    public Result<TRoot> Node(string name)
    {
        if (_index.TryGetValue(name, out var root))
            return Result<TRoot>.Succeeded(root);

        return Failure.From(DataNodeTreeLog<DataNodeTree<TRoot>>.RootNodeNotFound(_logger, name));
    }
}
