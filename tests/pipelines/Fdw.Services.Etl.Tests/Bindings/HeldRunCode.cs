using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>Stands in for the shared run code: records each call and holds the run until the scenario lets it end.</summary>
internal sealed class HeldRunCode : IPipelineRequestProcessor, IDisposable
{
    private readonly List<HeldRunCall> _calls = [];
    private readonly SemaphoreSlim _arrived = new(0);
    private readonly TaskCompletionSource _end = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Gets every call the run code was given.</summary>
    public IReadOnlyList<HeldRunCall> Calls => _calls;

    /// <summary>Gets a value indicating whether the last run the code was given has ended.</summary>
    public bool Finished { get; private set; }

    /// <summary>Lets the held run end.</summary>
    public void Release() => _end.TrySetResult();

    /// <inheritdoc />
    public void Dispose() => _arrived.Dispose();

    /// <summary>Waits for the run code's next call, failing when it is not called within <paramref name="patience"/>.</summary>
    public async Task<HeldRunCall> NextCall(TimeSpan patience)
    {
        if (!await _arrived.WaitAsync(patience).ConfigureAwait(false))
            throw new TimeoutException("the run code was not called");

        return _calls[^1];
    }

    /// <inheritdoc />
    public async Task ProcessRequest(PipelineExecutionRequest request, PipelineRunRefusal? refusal, PipelineRunHandle run, CancellationToken stoppingToken)
    {
        _calls.Add(new HeldRunCall(request, refusal, run, stoppingToken));
        _ = _arrived.Release();
        await _end.Task.ConfigureAwait(false);
        Finished = true;
    }
}
