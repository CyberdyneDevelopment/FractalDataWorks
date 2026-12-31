using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// Checks that the data sets a data set reads through each other end and nest no deeper than the host allows (FDW-8269): the rule the read of a
/// Graph data set applies, asked at the start of a run so the start refuses what the read would refuse, and never walks a cycle.
/// </summary>
/// <remarks>
/// Registered by the graph data set runner's service type, which holds the limit (<c>GraphDataSetNestingOptions.MaxDepth</c>); a host that runs graph
/// pipelines is refused at start without it (<c>GraphPipelineTypeBase</c>'s initialize step).
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataSetNestingCheck
{
    /// <summary>Checks a data set by its name, read as the caller.</summary>
    /// <param name="dataSetName">The data set; one the caller cannot see reads nothing, and so nests nothing.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success; or the cycle (DATA-21407), the depth past the limit (DATA-21411), a limit that is not stated (DATA <c>GraphDataSetLimitNotStated</c>), or the failure of a read.</returns>
    Task<Result> Check(string dataSetName, CancellationToken cancellationToken = default);
}
