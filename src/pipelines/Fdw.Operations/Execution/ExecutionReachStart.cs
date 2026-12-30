using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;

namespace Fdw.Operations.Execution;

/// <summary>
/// Reports at start which settings widen what callers reach; a host that cannot read or honor one does not start (FDW-8429, FDW-9110).
/// </summary>
/// <remarks>
/// The check runs in <see cref="StartingAsync"/>, before any hosted service starts.
/// </remarks>
internal sealed class ExecutionReachStart : IHostedLifecycleService
{
    private readonly IExecutionTenantScopes _scopes;

    /// <summary>Initializes a new instance of the <see cref="ExecutionReachStart"/> class.</summary>
    /// <param name="scopes">The tenant scopes.</param>
    public ExecutionReachStart(IExecutionTenantScopes scopes) => _scopes = scopes;

    /// <summary>Reads the settings and reports each one that is on.</summary>
    /// <param name="cancellationToken">The host's start token.</param>
    /// <returns>A task that ends when the settings are reported.</returns>
    /// <exception cref="OperationsStartRefusedException">A setting cannot be read, or one is on that the host cannot honor.</exception>
    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        var reported = await _scopes.ReportWidenedReach(cancellationToken).ConfigureAwait(false);
        if (!reported.IsSuccess)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new OperationsStartRefusedException(nameof(ExecutionReachStart), reported);
        }
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
