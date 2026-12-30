using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Hosts.Abstractions;

/// <summary>
/// Supplies PipelineRuns configuration. Registered and resolved as this type -- never as the base.
/// </summary>
/// <remarks>
/// It reads through the <c>ServerConfiguration</c> connection, as the Host domain does: the row is read while the host registers its services, before the
/// platform store's domains decide which background services the host runs.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPipelineRunsConfigurationProvider
    : IDomainConfigurationProvider<IPipelineRunsImplementationConfiguration>
{
    /// <summary>Gets whether the host has a PipelineRuns row, whether or not its implementation record is there.</summary>
    /// <param name="hostName">The host's name, which is the name of its row.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Whether the row is there, or the failure of the read.</returns>
    Task<Result<bool>> HasRow(string hostName, CancellationToken cancellationToken = default);
}
