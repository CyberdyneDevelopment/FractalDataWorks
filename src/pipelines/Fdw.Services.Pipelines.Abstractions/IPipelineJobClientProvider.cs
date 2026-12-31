using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Pipelines.Clients.Abstractions;

/// <summary>
/// Gives the <see cref="IPipelineJobClient"/> that sends pipeline job requests over a named connection.
/// </summary>
/// <remarks>
/// Which host runs a pipeline is configuration: a caller names the connection, or takes the one the host's
/// <c>PipelineJobDispatch</c> row names (<see cref="IPipelineJobDispatchConfigurationProvider"/>). No connection name
/// is held in code.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPipelineJobClientProvider
{
    /// <summary>
    /// Gets the job client that sends its requests to the address the HTTP connection <paramref name="connectionName"/> states.
    /// </summary>
    /// <param name="connectionName">The name of the platform's HTTP connection to the host that runs the pipeline.</param>
    /// <param name="cancellationToken">A token to cancel the read of the connection.</param>
    /// <returns>
    /// The client, or a failure with its message when no name is given, when the platform has no connection of that name, or when that
    /// connection is not an HTTP connection with an address.
    /// </returns>
    Task<Result<IPipelineJobClient>> Get(string connectionName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the job client over the connection this host's <c>PipelineJobDispatch</c> row names as its default.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>The client, or a failure with its message when the row cannot be read or its connection cannot be used.</returns>
    Task<Result<IPipelineJobClient>> GetDefault(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the HTTP client over the connection this host's <c>PipelineJobDispatch</c> row names as its default, for a caller that sends a request
    /// the job client has no method for, such as a relay that passes a request on to the host that runs pipelines.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>
    /// The client, carrying the connection's address, the allowed-address handler and the bearer-token handler; or a failure with its message
    /// when the row cannot be read or its connection cannot be used.
    /// </returns>
    Task<Result<HttpClient>> GetDefaultHttpClient(CancellationToken cancellationToken = default);
}
