using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Graphs;

/// <summary>
/// The nesting check the start of a run asks (FDW-8269): <see cref="GraphDataSetNesting"/> over the stored definitions, under the same limit the read of
/// a Graph data set keeps (<see cref="GraphDataSetNestingRunner"/>), so the start and the read cannot disagree.
/// </summary>
public sealed class GraphDataSetNestingCheck : IDataSetNestingCheck
{
    private readonly IGraphDataSetSources _sources;
    private readonly GraphDataSetNestingOptions _options;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="GraphDataSetNestingCheck"/> class.</summary>
    /// <param name="sources">Reads the data sets, as the caller.</param>
    /// <param name="options">How deep data sets may nest.</param>
    /// <param name="logger">The logger.</param>
    public GraphDataSetNestingCheck(IGraphDataSetSources sources, GraphDataSetNestingOptions options, ILogger<GraphDataSetNestingCheck>? logger = null)
    {
        _sources = sources;
        _options = options;
        _logger = logger ?? NullLogger<GraphDataSetNestingCheck>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Check(string dataSetName, CancellationToken cancellationToken = default)
    {
        if (_options.MaxDepth < 1)
        {
            return Failure.From(DataServiceResultCodes.ByName("GraphDataSetLimitNotStated"), _logger, ResultDetails.Create("dataSet", dataSetName, "limit", nameof(GraphDataSetNestingOptions.MaxDepth), "value", _options.MaxDepth));
        }

        return await GraphDataSetNesting.Check(dataSetName, _sources, _options.MaxDepth, _logger, cancellationToken).ConfigureAwait(false);
    }
}
