using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>Tests for the cut-off runs whose restart limit could not be read at host start (FDW-10818).</summary>
public sealed class PipelineCutOffRunRetryTests
{
    // Every timer is due at once.
    private sealed class DueAtOnce : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => base.CreateTimer(callback, state, TimeSpan.Zero, period);
    }

    private readonly Mock<IPipelineRunRequestStore> _store = new();
    private readonly Mock<IEffectiveSettingsProvider> _settings = new();
    private readonly Mock<ISlotRole> _role = new();
    private readonly PipelineRunsInHand _inHand = new();
    private readonly List<Guid> _started = [];
    private readonly InterruptedRun _cutOff = new(Request("monthly-sales"), 0);
    private readonly PipelineExecutionRequest _again = Request("monthly-sales");

    private static PipelineExecutionRequest Request(string pipeline) => new()
    {
        ExecutionId = Guid.NewGuid(), PipelineId = Guid.NewGuid(), PipelineName = pipeline, TriggerSource = "Api", TenantId = Guid.NewGuid(), RunRoles = ["DataWriter"]
    };

    private static IGenericResult<StatedSetting<int>> Unreadable() => GenericResult<StatedSetting<int>>.Failure(new GenericMessage("the settings store does not answer"));

    private static IGenericResult<StatedSetting<int>> Limit(int limit) => GenericResult<StatedSetting<int>>.Success(StatedSetting<int>.Of(limit));

    private (StoredRunsAtStart StoredRuns, PipelineCutOffRunRetry Retry) Sut(params IGenericResult<StatedSetting<int>>[] reads)
    {
        var answers = new Queue<IGenericResult<StatedSetting<int>>>(reads);
        _settings.Setup(s => s.Read<int>(SettingDefinitions.MaxPipelineRunRestarts, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(() => answers.Dequeue());
        _store.Setup(s => s.Recover(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<PipelineRunRecovery>.Success(new PipelineRunRecovery([], [], [_cutOff], 0)));
        _store.Setup(s => s.CommittedLoads(_cutOff, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IReadOnlyList<CommittedLoad>>.Success([]));
        _store.Setup(s => s.StartAgain(_cutOff, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<PipelineExecutionRequest>.Success(_again));
        _store.Setup(s => s.GiveUp(_cutOff, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        _role.Setup(r => r.BackgroundWorkMayRun()).Returns(GenericResult<bool>.Success(true));
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current);
        var scopes = new ServiceCollection().AddSingleton(_settings.Object).AddSingleton(accessor.Object).AddSingleton<TimeProvider>(new DueAtOnce())
            .AddSingleton(PipelineRunClaimSettingsHolder.Of(new PipelineRunClaimSettings(60, 1, 1, 1000))).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        var storedRuns = new StoredRunsAtStart(_store.Object, Mock.Of<IPipelineRunHolds>(), scopes, _role.Object, NullLogger.Instance);
        return (storedRuns, new PipelineCutOffRunRetry(storedRuns, _inHand, scopes, Start, NullLogger.Instance));
    }

    private Task<Task> Start(PipelineExecutionRequest request, CancellationToken cancellationToken)
    {
        _started.Add(request.ExecutionId);
        return Task.FromResult(Task.CompletedTask);
    }

    private void NoRunIsClosed() => _store.Verify(s => s.GiveUp(It.IsAny<InterruptedRun>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARunWhoseLimitCannotBeReadIsLeftAtTheStartAndStartedAgainByTheFirstPassThatReadsIt()
    {
        var (storedRuns, retry) = Sut(Unreadable(), Unreadable(), Limit(1));

        var taken = await storedRuns.TakeUp(TestContext.Current.CancellationToken);

        taken.IsSuccess.ShouldBeTrue(taken.CurrentMessage);
        taken.Value.ShouldNotBeNull().ShouldBeEmpty();
        storedRuns.HasCutOffRunsLeft.ShouldBeTrue();
        _store.Verify(s => s.StartAgain(It.IsAny<InterruptedRun>(), It.IsAny<CancellationToken>()), Times.Never);

        var running = await retry.Run(TestContext.Current.CancellationToken);

        running.Count.ShouldBe(1);
        _started.ShouldBe([_again.ExecutionId]);
        _inHand.Holds(_again.ExecutionId).ShouldBeTrue();
        storedRuns.HasCutOffRunsLeft.ShouldBeFalse();
        _store.Verify(s => s.Recover(It.IsAny<CancellationToken>()), Times.Once);
        _store.Verify(s => s.StartAgain(_cutOff, It.IsAny<CancellationToken>()), Times.Once);
        NoRunIsClosed();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ALaterPassThatFindsTheSettingNotSetClosesTheRunWithThatReason()
    {
        var (storedRuns, retry) = Sut(Unreadable(), GenericResult<StatedSetting<int>>.Success(StatedSetting<int>.Nothing));
        await storedRuns.TakeUp(TestContext.Current.CancellationToken);

        (await retry.Run(TestContext.Current.CancellationToken)).ShouldBeEmpty();

        _started.ShouldBeEmpty();
        storedRuns.HasCutOffRunsLeft.ShouldBeFalse();
        _store.Verify(s => s.GiveUp(_cutOff, It.Is<string>(reason => reason.Contains("MaxPipelineRunRestarts is not set")), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ALimitReadAtTheStartLeavesNoRunForALaterPass()
    {
        var (storedRuns, retry) = Sut(Limit(1));

        var taken = await storedRuns.TakeUp(TestContext.Current.CancellationToken);

        taken.Value.ShouldNotBeNull().ShouldBe([_again]);
        (await retry.Run(TestContext.Current.CancellationToken)).ShouldBeEmpty();
        _started.ShouldBeEmpty();
        _settings.Verify(s => s.Read<int>(SettingDefinitions.MaxPipelineRunRestarts, null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACopyThatIsNoLongerLiveLeavesTheRunsAsTheyAre(bool isRoleKnown)
    {
        var (storedRuns, _) = Sut(Unreadable());
        await storedRuns.TakeUp(TestContext.Current.CancellationToken);
        _role.Setup(r => r.BackgroundWorkMayRun()).Returns(
            isRoleKnown ? GenericResult<bool>.Success(false) : GenericResult<bool>.Failure(new GenericMessage("the role file cannot be read")));

        (await storedRuns.LookAgain(TestContext.Current.CancellationToken)).ShouldBeEmpty();

        storedRuns.HasCutOffRunsLeft.ShouldBeTrue();
        _settings.Verify(s => s.Read<int>(SettingDefinitions.MaxPipelineRunRestarts, null, null, It.IsAny<CancellationToken>()), Times.Once);
        NoRunIsClosed();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ANewRunThatIsInHandAlreadyIsNotStartedTwice()
    {
        var (storedRuns, retry) = Sut(Unreadable(), Limit(1));
        await storedRuns.TakeUp(TestContext.Current.CancellationToken);
        _ = _inHand.Begin(_again.ExecutionId);

        (await retry.Run(TestContext.Current.CancellationToken)).ShouldBeEmpty();

        _started.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AHostThatStopsBeforeTheLimitIsReadEndsThePassesAndLeavesTheRuns()
    {
        var (storedRuns, retry) = Sut(Unreadable());
        await storedRuns.TakeUp(TestContext.Current.CancellationToken);
        using var stopping = new CancellationTokenSource();
        await stopping.CancelAsync();

        (await retry.Run(stopping.Token)).ShouldBeEmpty();

        storedRuns.HasCutOffRunsLeft.ShouldBeTrue();
        NoRunIsClosed();
    }
}
