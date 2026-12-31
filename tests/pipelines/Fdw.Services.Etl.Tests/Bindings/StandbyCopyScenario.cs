using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.AtOnceRecovery;
using Fdw.Services.Etl.Execution.Claims;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// What one scenario of AStandbyCopyTakesUpNoStoredRun.feature or AStandbyCopySweepsNoLapsedClaim.feature (FDW-8432) holds: the scripted role
/// of the copy, a run store and a claim procedure that count what reached them, and the log by event id.
/// </summary>
internal sealed class StandbyCopyScenario
{
    // The event ids of SlotRoleLog.PassSkippedStandby and PassSkippedRoleUnknown.
    public const int SkippedStandbyEvent = 11595;

    public const int SkippedUnknownEvent = 11596;

    // The event ids of PipelineRunRecoveryLog.StandbyTakesUpNoStoredRun and RoleUnknownTakesUpNoStoredRun: the executor's start says it at Information.
    public const int TookUpNoneStandbyEvent = 22726;

    public const int TookUpNoneUnknownEvent = 22727;

    private readonly Mock<IPipelineRunRequestStore> _store = new();
    private readonly Mock<IPipelineRunClaimService> _claims = new();
    private readonly RecordingLogger _logger = new();

    public ScriptedRole? Role { get; set; }

    public IReadOnlyList<PipelineExecutionRequest> TakenUp { get; private set; } = [];

    /// <summary>What the start work gave back (FDW-8827): success when the service started, else the messages the host's refused start carries (FDW-9078).</summary>
    public Result? Started { get; private set; }

    /// <summary>The identity the first sweep asked the claim procedure with.</summary>
    public IAuthenticationContext? SweptAs { get; private set; }

    private bool _claimsFail;

    public int StoreReads => _store.Invocations.Count(i => string.Equals(i.Method.Name, nameof(IPipelineRunRequestStore.Recover), StringComparison.Ordinal));

    public int Sweeps => _claims.Invocations.Count(i => string.Equals(i.Method.Name, nameof(IPipelineRunClaimService.Renew), StringComparison.Ordinal));

    public int Logged(int eventId) => _logger.CountOf(eventId);

    public static Result<bool> Live() => Result<bool>.Succeeded(true);

    public static Result<bool> Standby() => Result<bool>.Succeeded(false);

    public static Result<bool> Unknown() =>
        Failure.From(SlotRoleLog<StandbyCopyScenario>.RoleFileUnreadable(NullLogger<StandbyCopyScenario>.Instance, "/var/lib/app-slots/test/role", "gone"));

    public void StoredRun(string pipeline)
    {
        var request = new PipelineExecutionRequest
        {
            ExecutionId = Guid.NewGuid(), PipelineId = Guid.NewGuid(), PipelineName = pipeline, TriggerSource = "Schedule", RunRoles = ["DataWriter"],
        };
        _store.Setup(s => s.Recover(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PipelineRunRecovery>.Succeeded(new PipelineRunRecovery([request], [], [], 0)));
    }

    /// <summary>The store cannot read the stored runs: it answers a failure of its own, as an unreachable store does.</summary>
    public void StoreCannotBeRead() => _store.Setup(s => s.Recover(It.IsAny<CancellationToken>()))
        .ReturnsAsync(Failure.From(PipelineRunRecoveryLog<StandbyCopyScenario>.RequestUnreadable(NullLogger<StandbyCopyScenario>.Instance, Guid.NewGuid(), "the store could not be signed in to")));

    /// <summary>The claim procedure cannot be asked: it answers a failure of its own.</summary>
    public void ClaimsCannotBeAsked()
    {
        _claimsFail = true;
        _claims.Setup(c => c.Renew(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(PipelineRunRecoveryLog<StandbyCopyScenario>.RequestUnreadable(NullLogger<StandbyCopyScenario>.Instance, Guid.NewGuid(), "the store could not be signed in to")));
    }

    /// <summary>
    /// The claim procedure answers the first sweep and fails every one after it. A first sweep that fails refuses the host's start (FDW-8827), so a scenario about a
    /// later sweep lets the first one work.
    /// </summary>
    public void ClaimsCanBeAskedAtTheFirstSweepOnly()
    {
        _claimsFail = true;
        var asked = 0;
        _claims.Setup(c => c.Renew(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Interlocked.Increment(ref asked) == 1
                ? Result<PipelineRunRenewed>.Succeeded(new PipelineRunRenewed([], []))
                : Failure.From(PipelineRunRecoveryLog<StandbyCopyScenario>.RequestUnreadable(NullLogger<StandbyCopyScenario>.Instance, Guid.NewGuid(), "the store could not be signed in to")));
    }

    /// <summary>Does what the run executor does first when it starts: takes up the stored runs, if this copy may.</summary>
    public async Task StartExecutor()
    {
        var steps = new StoredRunsAtStart(
            _store.Object, Mock.Of<IPipelineRunHolds>(), new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), RoleStated(), _logger.ForOwner<StoredRunsAtStart>());
        var taken = await steps.TakeUp(TestContext.Current.CancellationToken);
        Started = taken.WithoutValue();
        TakenUp = taken.HasSucceeded(out var takenRuns) && takenRuns is { } runs ? runs : [];
    }

    /// <summary>Does the first sweep as the host's start work, which the platform's Initialize phase asks for before the host listens (FDW-8827).</summary>
    public async Task StartSweepWork()
    {
        var host = new Mock<IHostEnvironment>();
        host.SetupGet(h => h.ApplicationName).Returns("reference-etl");
        var role = RoleStated();
        var caller = new AuthenticationContextAccessor();
        if (!_claimsFail)
        {
            _claims.Setup(c => c.Renew(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Callback(() => SweptAs = caller.Current)
                .ReturnsAsync(Result<PipelineRunRenewed>.Succeeded(new PipelineRunRenewed([], [])));
        }

        var services = new ServiceCollection().AddSingleton(_claims.Object).AddSingleton(host.Object).AddSingleton<ISlotRole>(role)
            .AddSingleton<IAuthenticationContextAccessor>(caller).BuildServiceProvider();
        using var sweep = new PipelineAtOnceRecoveryService(
            new PipelineAtOnceRecovery(new NoRecords(), new NoPipelines(), NullLogger<PipelineAtOnceRecovery>.Instance),
            services.GetRequiredService<IServiceScopeFactory>(), PipelineRunClaimSettingsHolder.Of(new PipelineRunClaimSettings(60, 1, 1, 1000)), role, _logger);
        try
        {
            await sweep.StartAsync(TestContext.Current.CancellationToken);
            Started = Result.Succeeded();
        }
        catch (PipelineStartRefusedException refused)
        {
            // The host's start is refused by this exception (FDW-9078): the failure the steps read is the messages it carries.
            Started = Failure.From(refused.Messages);
        }
        finally
        {
            await sweep.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Runs the sweep until its role has been asked a third time, which is after the first two sweeps have ended.</summary>
    public async Task RunSweepTwice()
    {
        var role = RoleStated();
        if (!_claimsFail)
        {
            _claims.Setup(c => c.Renew(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<PipelineRunRenewed>.Succeeded(new PipelineRunRenewed([], [])));
        }

        var host = new Mock<IHostEnvironment>();
        host.SetupGet(h => h.ApplicationName).Returns("reference-etl");
        var services = new ServiceCollection()
            .AddSingleton(_claims.Object)
            .AddSingleton(host.Object)
            .AddSingleton<ISlotRole>(role)
            .AddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>()
            .BuildServiceProvider();
        // The shortest renewal there is, one second: the role script, not time, decides which sweeps run.
        using var sweep = new PipelineAtOnceRecoveryService(
            new PipelineAtOnceRecovery(new NoRecords(), new NoPipelines(), NullLogger<PipelineAtOnceRecovery>.Instance),
            services.GetRequiredService<IServiceScopeFactory>(), PipelineRunClaimSettingsHolder.Of(new PipelineRunClaimSettings(60, 1, 1, 1000)), role, _logger);
        await sweep.StartAsync(TestContext.Current.CancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        while (role.Asked < 3)
            await Task.Delay(10, timeout.Token);
        await sweep.StopAsync(TestContext.Current.CancellationToken);
    }

    private ScriptedRole RoleStated() => Role ?? throw new InvalidOperationException("The scenario states the copy's role first.");

    /// <summary>A role that gives the scripted answers, one per question, then the last one again, and counts the questions.</summary>
    internal sealed class ScriptedRole : ISlotRole
    {
        private readonly Result<bool>[] _answers;
        private readonly ISlotRole? _real;
        private int _asked;

        public ScriptedRole(params Result<bool>[] answers) => _answers = answers;

        private ScriptedRole(ISlotRole real)
        {
            _answers = [];
            _real = real;
        }

        public string? SlotName => _real?.SlotName;

        public int Asked => Volatile.Read(ref _asked);

        /// <summary>The real role of a host that declares no slot file, asked through this one so a test can count the questions.</summary>
        public static ScriptedRole OfAHostWithNoSlotFile()
        {
            if (Environment.GetEnvironmentVariable(Fdw.Services.Data.Configuration.SlotFile.EnvironmentVariableName) is { } declared)
                throw new InvalidOperationException($"This test needs a process with no slot file, and APP_SLOT_FILE is '{declared}'.");
            var real = Fdw.Services.Data.Slots.SlotRole.Create(NullLogger<ScriptedRole>.Instance);
            return real.HasSucceeded(out var realValue) && realValue is { } role
                ? new ScriptedRole(role)
                : throw new InvalidOperationException(string.Concat("The slot role of a host with no slot file could not be made: ", real.CurrentMessage));
        }

        public Result<bool> BackgroundWorkMayRun()
        {
            var index = Interlocked.Increment(ref _asked) - 1;
            if (_real is not null)
                return _real.BackgroundWorkMayRun();
            return _answers[Math.Min(index, _answers.Length - 1)];
        }
    }

    // No claim is answered in these scenarios, so settling reads no record and no pipeline.
    private sealed class NoRecords : IHalfDoneRunRecords
    {
        public Task<Result<HalfDoneRunRow?>> Read(Guid tenantId, Guid executionId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("No claim is answered in these scenarios.");

        public Task<Result> Close(Guid tenantId, Guid executionId, string reason, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("No claim is answered in these scenarios.");
    }

    private sealed class NoPipelines : IHalfDonePipelines
    {
        public Task<Result<HalfDonePipeline?>> RuleOf(Guid tenantId, Guid pipelineId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("No claim is answered in these scenarios.");
    }

    private sealed class RecordingLogger : ILogger<PipelineAtOnceRecoveryService>
    {
        private readonly List<int> _events = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_events) _events.Add(eventId.Id);
        }

        public int CountOf(int eventId)
        {
            lock (_events) return _events.Count(e => e == eventId);
        }
    }
}
