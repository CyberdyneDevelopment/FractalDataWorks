using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Tests.Scenarios;

/// <summary>
/// The real scheduler loop whose pass answers what the scenario states for a number of passes, and an empty success after them, so the loop's lines for exactly
/// those passes can be counted (FDW-8360).
/// </summary>
internal sealed class UnreadScheduleLoop : SchedulerBackgroundServiceBase
{
    private readonly IGenericResult _answer;
    private readonly int _passes;
    private int _evaluated;

    public UnreadScheduleLoop(ISlotRole role, ILogger logger, IGenericResult answer, int passes)
        : base(new AuthenticationContextAccessor(), role, logger)
    {
        _answer = answer;
        _passes = passes;
    }

    /// <summary>Completes once every counted pass has finished: the pass after the last has started.</summary>
    public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override TimeSpan EvaluationInterval => TimeSpan.FromMilliseconds(1);

    protected override Task<IGenericResult> Evaluate(CancellationToken cancellationToken)
    {
        _evaluated++;
        if (_evaluated <= _passes)
            return Task.FromResult(_answer);

        Done.TrySetResult();
        return Task.FromResult(GenericResult.Success());
    }
}
