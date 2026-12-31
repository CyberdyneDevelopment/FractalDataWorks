using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Scheduling.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Scheduling.Tests;

/// <summary>
/// The scheduler loop runs every evaluation as the system: a scheduler reads every tenant's
/// schedules, and a pass that ran with no context would open its connections as the deny principal
/// and see none of them.
/// </summary>
public sealed class SchedulerBackgroundServiceBaseTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task EachEvaluationRunsInTheSystemContextAndRestoresThePreviousOne()
    {
        var accessor = new AuthenticationContextAccessor();
        var previous = accessor.Current;
        var loop = new RecordingLoop(accessor, new ScriptedRole(Result<bool>.Succeeded(true)), passes: 2);

        await loop.StartAsync(TestContext.Current.CancellationToken);
        await loop.Done.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await loop.StopAsync(TestContext.Current.CancellationToken);

        loop.SystemDuringEvaluation.ShouldBe([true, true]);
        accessor.Current.ShouldBeSameAs(previous);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Slots")]
    public async Task AStandbyCopyEvaluatesNothingButKeepsAskingTheRole()
    {
        var role = new ScriptedRole(Result<bool>.Succeeded(false));
        var loop = new RecordingLoop(new AuthenticationContextAccessor(), role, passes: 1);

        await loop.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntil(() => role.Asked >= 4);
        await loop.StopAsync(TestContext.Current.CancellationToken);

        loop.SystemDuringEvaluation.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Slots")]
    public async Task ASwapMakesTheNextPassEvaluate()
    {
        var role = new ScriptedRole(Result<bool>.Succeeded(false), Result<bool>.Succeeded(false), Result<bool>.Succeeded(true));
        var loop = new RecordingLoop(new AuthenticationContextAccessor(), role, passes: 1);

        await loop.StartAsync(TestContext.Current.CancellationToken);
        await loop.Done.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await loop.StopAsync(TestContext.Current.CancellationToken);

        role.Asked.ShouldBeGreaterThanOrEqualTo(3);
        loop.SystemDuringEvaluation.Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Slots")]
    public async Task ACopyThatCannotReadItsRoleEvaluatesNothing()
    {
        var unknown = Failure.From(SchedulerLoopLog<SchedulerBackgroundServiceBaseTests>.PassSkippedRoleUnknown(NullLogger<SchedulerBackgroundServiceBaseTests>.Instance));
        var role = new ScriptedRole(unknown);
        var loop = new RecordingLoop(new AuthenticationContextAccessor(), role, passes: 1);

        await loop.StartAsync(TestContext.Current.CancellationToken);
        await WaitUntil(() => role.Asked >= 3);
        await loop.StopAsync(TestContext.Current.CancellationToken);

        loop.SystemDuringEvaluation.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public async Task APassWhoseEvaluationFailedLogsTheCausesCodeAndNoCompletedLine()
    {
        var logger = new CapturingLogger();
        // Why a failure-band cause (FDW-6067): Failure refuses a message numbered below 20000, and the skipped-pass line (11014) is a log line, not a failure.
        var cause = ScheduleFailureLog<SchedulerBackgroundServiceBaseTests>.EvaluatorNotRegistered(NullLogger<SchedulerBackgroundServiceBaseTests>.Instance);
        var loop = new RecordingLoop(new AuthenticationContextAccessor(), new ScriptedRole(Result<bool>.Succeeded(true)), passes: 3, logger.ForOwner<RecordingLoop>(), Failure.From(cause));

        await loop.StartAsync(TestContext.Current.CancellationToken);
        await loop.Done.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await loop.StopAsync(TestContext.Current.CancellationToken);

        var failures = logger.Entries.Where(entry => entry.EventId.Id == 11021).ToList();
        failures.ShouldNotBeEmpty();
        failures.ShouldAllBe(entry => entry.Level == LogLevel.Error && entry.Text.Contains(cause.Code!, StringComparison.Ordinal));
        logger.Entries.ShouldNotContain(entry => entry.EventId.Id == 11009);
        loop.SystemDuringEvaluation.Count.ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public async Task APassThatSucceededLogsItsCompletedLineAndNoFailure()
    {
        var logger = new CapturingLogger();
        var loop = new RecordingLoop(new AuthenticationContextAccessor(), new ScriptedRole(Result<bool>.Succeeded(true)), passes: 2, logger.ForOwner<RecordingLoop>(), Result.Succeeded());

        await loop.StartAsync(TestContext.Current.CancellationToken);
        await loop.Done.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await loop.StopAsync(TestContext.Current.CancellationToken);

        logger.Entries.ShouldContain(entry => entry.EventId.Id == 11009);
        logger.Entries.ShouldNotContain(entry => entry.EventId.Id == 11021);
    }

    private static async Task WaitUntil(Func<bool> done)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!done() && DateTime.UtcNow < deadline)
            await Task.Delay(5, TestContext.Current.CancellationToken);
    }

    private sealed class ScriptedRole(params Result<bool>[] answers) : ISlotRole
    {
        public string? SlotName => null;

        private int _next;

        public int Asked => _next;

        public Result<bool> BackgroundWorkMayRun()
        {
            var answer = answers[Math.Min(_next, answers.Length - 1)];
            _next++;
            return answer;
        }
    }

    private sealed class RecordingLoop : SchedulerBackgroundServiceBase
    {
        private readonly IAuthenticationContextAccessor _accessor;
        private readonly int _passes;

        private readonly Result _answer;

        public RecordingLoop(IAuthenticationContextAccessor accessor, ISlotRole role, int passes, ILogger<RecordingLoop>? logger = null, Result? answer = null)
            : base(accessor, role, logger)
        {
            _accessor = accessor;
            _passes = passes;
            _answer = answer ?? Result.Succeeded();
        }

        public List<bool> SystemDuringEvaluation { get; } = [];

        public TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override TimeSpan EvaluationInterval => TimeSpan.FromMilliseconds(1);

        protected override Task<Result> Evaluate(CancellationToken cancellationToken)
        {
            if (SystemDuringEvaluation.Count < _passes)
            {
                SystemDuringEvaluation.Add(_accessor.Current?.IsSystemContext == true);
                if (SystemDuringEvaluation.Count == _passes)
                    Done.TrySetResult();
            }

            return Task.FromResult(_answer);
        }
    }

    private sealed class CapturingLogger : ILogger
    {
        private readonly object _gate = new();
        private readonly List<(EventId EventId, LogLevel Level, string Text)> _entries = [];

        public IReadOnlyList<(EventId EventId, LogLevel Level, string Text)> Entries
        {
            get
            {
                lock (_gate)
                {
                    return [.. _entries];
                }
            }
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_gate)
            {
                _entries.Add((eventId, logLevel, formatter(state, exception)));
            }
        }
    }
}
