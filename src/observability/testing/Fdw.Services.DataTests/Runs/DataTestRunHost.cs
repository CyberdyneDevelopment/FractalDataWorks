using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.DataTests.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.DataTests.Runs;

/// <summary>
/// Runs submitted data test runs after the request that submitted them has ended. A run keeps its caller: the ambient authentication
/// context flows into it, and it takes its services from a scope of its own. A host that stops cancels its runs and waits for them to
/// be recorded.
/// </summary>
public sealed class DataTestRunHost : IHostedService, IDisposable
{
    private readonly ConcurrentDictionary<Task, byte> _running = new();
    private readonly CancellationTokenSource _stopping = new();
    private readonly IServiceScopeFactory _scopes;
    private readonly int _places;
    private readonly ILogger<DataTestRunHost> _logger;
    private int _taken;

    /// <summary>Initializes a new instance of the <see cref="DataTestRunHost"/> class.</summary>
    /// <param name="scopes">Makes each run's scope.</param>
    /// <param name="maxRunsAtOnce">How many submitted runs may run at once.</param>
    /// <param name="logger">The logger.</param>
    public DataTestRunHost(IServiceScopeFactory scopes, int maxRunsAtOnce, ILogger<DataTestRunHost>? logger = null)
    {
        _scopes = scopes;
        _places = maxRunsAtOnce;
        _logger = logger ?? NullLogger<DataTestRunHost>.Instance;
    }

    /// <summary>Gets the token that is cancelled when the host stops.</summary>
    public CancellationToken Stopping => _stopping.Token;

    /// <inheritdoc/>
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc/>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stopping.CancelAsync().ConfigureAwait(false);

        using var cutoff = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var ended = Task.WhenAll(_running.Keys.ToArray());
        var first = await Task.WhenAny(ended, Task.Delay(Timeout.InfiniteTimeSpan, cutoff.Token)).ConfigureAwait(false);
        await cutoff.CancelAsync().ConfigureAwait(false);
        if (!ReferenceEquals(first, ended))
            DataTestRunsLog.StopCutOff(_logger, _running.Count);
    }

    /// <inheritdoc/>
    public void Dispose() => _stopping.Dispose();

    internal IGenericResult<IDisposable> Take(string suiteName)
    {
        if (Interlocked.Increment(ref _taken) <= _places)
            return GenericResult<IDisposable>.Success(new Place(this));

        Interlocked.Decrement(ref _taken);
        return GenericResult<IDisposable>.Failure(DataTestRunsLog.RunsFull(_logger, suiteName, _places));
    }

    internal void Start(Guid executionId, IDisposable place, IDisposable hold, Func<IServiceProvider, Task<IGenericResult<DataTestRun>>> run)
    {
        var task = Task.Run(
            async () =>
            {
                try
                {
                    var scope = _scopes.CreateAsyncScope();
                    await using (scope.ConfigureAwait(false))
                    {
                        var ran = await run(scope.ServiceProvider).ConfigureAwait(false);
                        if (ran.IsFailure)
                            DataTestRunsLog.RunNotRecorded(_logger, executionId, ran.CurrentMessage ?? string.Empty);
                    }
                }
                catch (Exception exception)
                {
                    DataTestRunsLog.RunEndedWithException(_logger, exception, executionId);
                }
                finally
                {
                    hold.Dispose();
                    place.Dispose();
                }
            },
            CancellationToken.None);

        _running[task] = 0;
        _ = task.ContinueWith(
            ended => _running.TryRemove(ended, out _), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private sealed class Place(DataTestRunHost host) : IDisposable
    {
        private int _returned;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _returned, 1) == 0)
                Interlocked.Decrement(ref host._taken);
        }
    }
}
