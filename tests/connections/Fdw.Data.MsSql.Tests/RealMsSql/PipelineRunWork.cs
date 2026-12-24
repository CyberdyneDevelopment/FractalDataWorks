using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Etl;
using Fdw.Services.Etl.Abstractions;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>The work of a run, which goes on after it is told to stop until the scenario ends it (FDW-10512).</summary>
internal sealed class PipelineRunWork
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private readonly TaskCompletionSource _begun = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _told = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<string> _end = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IGenericResult<IEtlPipelineExecutionResult> _failure = GenericResult<IEtlPipelineExecutionResult>.Failure(new GenericMessage("The work failed."));

    /// <summary>Waits until the work has begun.</summary>
    /// <returns>A task that completes when it has.</returns>
    public Task HasBegun() => _begun.Task.WaitAsync(Patience, TestContext.Current.CancellationToken);

    /// <summary>Gets a value indicating whether the work has begun.</summary>
    public bool IsBegun => _begun.Task.IsCompleted;

    /// <summary>Waits until the work is told to stop.</summary>
    /// <returns>A task that completes when it is.</returns>
    public Task IsToldToStop() => _told.Task.WaitAsync(Patience, TestContext.Current.CancellationToken);

    /// <summary>Gets a value indicating whether the work was told to stop.</summary>
    public bool WasToldToStop => _told.Task.IsCompleted;

    /// <summary>Ends the work: it "stops" once it is told to, "finishes" or "fails".</summary>
    /// <param name="end">The end.</param>
    public void End(string end) => _end.TrySetResult(end);

    /// <summary>Ends the work with a failure.</summary>
    /// <param name="failure">The failure.</param>
    public void FailWith(IGenericResult<IEtlPipelineExecutionResult> failure)
    {
        _failure = failure;
        End("fails");
    }

    /// <summary>Does the work.</summary>
    /// <param name="run">The run.</param>
    /// <param name="cancellationToken">The run's token.</param>
    /// <returns>The result of finished work.</returns>
    public async Task<IGenericResult<IEtlPipelineExecutionResult>> Do(Guid run, CancellationToken cancellationToken)
    {
        await using var telling = cancellationToken.Register(() => _told.TrySetResult());
        _begun.TrySetResult();
        switch (await _end.Task)
        {
            case "finishes":
                return GenericResult<IEtlPipelineExecutionResult>.Success(EtlPipelineExecutionResult.Success(run, 0, 0, 0));
            case "fails":
                return _failure;
            case "stops":
                await _told.Task;
                throw new OperationCanceledException(cancellationToken);
            case var end:
                throw new InvalidOperationException($"The work stops, finishes or fails; '{end}' is none of them.");
        }
    }
}
