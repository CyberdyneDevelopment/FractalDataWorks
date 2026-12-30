using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Buffering.Logging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Buffering;

/// <summary>
/// Drains the Host-scoped writers when the host stops (FDW-9639), within the stop grace period: the stop's token ends the wait, and each writer that
/// gives up says how many calls it did not write.
/// </summary>
public sealed class BufferedHostDrain : IHostedService
{
    private readonly BufferedHostWriters _writers;
    private readonly ILogger<BufferedHostDrain> _logger;

    /// <summary>Initializes a new instance of the <see cref="BufferedHostDrain"/> class.</summary>
    /// <param name="writers">The Host-scoped writers.</param>
    /// <param name="logger">The logger.</param>
    public BufferedHostDrain(BufferedHostWriters writers, ILogger<BufferedHostDrain>? logger = null)
    {
        _writers = writers;
        _logger = logger ?? NullLogger<BufferedHostDrain>.Instance;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        BufferedWriterLog<BufferedHostDrain>.HostWritersDraining(_logger, _writers.Count);
        _ = await _writers.Drain(cancellationToken).ConfigureAwait(false);
    }
}
