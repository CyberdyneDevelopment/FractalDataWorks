using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Pipelines.Clients.Abstractions;

/// <summary>
/// Reads the <c>PipelineJobDispatch</c> domain: where this host sends a pipeline job request whose caller names no connection.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPipelineJobDispatchConfigurationProvider
    : IDomainConfigurationProvider<IPipelineJobDispatchImplementationConfiguration>
{
    /// <summary>
    /// Gets this host's dispatch row: the domain's one current row.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The row, or a failure when the domain cannot be read or does not hold exactly one current row.</returns>
    Task<Result<IPipelineJobDispatchImplementationConfiguration>> GetCurrent(CancellationToken cancellationToken = default);
}
