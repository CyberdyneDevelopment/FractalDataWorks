using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.Claims;

namespace Fdw.Services.Etl.Tests.Execution.Claims;

/// <summary>
/// FDW-8012: the scheduler is told where a run's claim stands as the claim service answers it, so the run queue says whether a run in flight still waits for its claim. A claim call that answers says
/// Waiting or Claimed, a release says the run holds no claim, and a call that fails changes nothing.
/// </summary>
public sealed class ScheduledPipelineRunClaimsTests
{
    private static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid Execution = Guid.Parse("33333333-0000-0000-0000-000000000003");
    private static readonly Guid Pipeline = Guid.Parse("44444444-0000-0000-0000-000000000004");
    private static readonly PipelineRunClaimRequest Request = new(Tenant, Execution, Pipeline, [], "Reference.Etl.Server", null);

    private readonly Mock<IPipelineRunClaimService> _claims = new(MockBehavior.Strict);
    private readonly PipelineRunScheduler _scheduler = new(TimeProvider.System);

    private Task<PipelineRunPlace> Admit() => _scheduler.Enter(
        PipelineRunClaim.Writing(new PipelineRunIdentity(Execution, Pipeline, "Chat", Tenant), [], new PipelineRunLimitValues(8, 8), null) with { StatedKey = "c-9" },
        TestContext.Current.CancellationToken);

    private void Answers(Guid executionId, string state) =>
        _claims.Setup(c => c.Claim(It.IsAny<PipelineRunClaimRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<PipelineRunClaimOutcome>.Success(new PipelineRunClaimOutcome(executionId, PipelineRunClaimStates.ByName(state), 0, [])));

    private PipelineRunQueueEntry Listed() => _scheduler.Snapshot().Running.ShouldHaveSingleItem();

    private ScheduledPipelineRunClaims Sut() => new(_claims.Object, _scheduler);

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    [InlineData("Waiting")]
    [InlineData("Claimed")]
    public async Task TheListAnswersTheRunsKeyAndWhereItsClaimStands(string state)
    {
        await Admit();
        Answers(Execution, state);

        await Sut().Claim(Request, TestContext.Current.CancellationToken);

        Listed().StatedKey.ShouldBe("c-9");
        Listed().ClaimState.ShouldNotBeNull().Name.ShouldBe(state);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunThatHandsItsClaimBackHasNoClaimState()
    {
        await Admit();
        Answers(Execution, "Claimed");
        _claims.Setup(c => c.Release(Execution, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<PipelineRunReleased>.Success(new PipelineRunReleased([], [])));
        await Sut().Claim(Request, TestContext.Current.CancellationToken);

        await Sut().Release(Execution, TestContext.Current.CancellationToken);

        Listed().ClaimState.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AReleaseThatFailsLeavesWhatTheListSaid()
    {
        await Admit();
        Answers(Execution, "Claimed");
        _claims.Setup(c => c.Release(Execution, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<PipelineRunReleased>.Failure(new GenericMessage("not released")));
        await Sut().Claim(Request, TestContext.Current.CancellationToken);

        await Sut().Release(Execution, TestContext.Current.CancellationToken);

        Listed().ClaimState.ShouldNotBeNull().Name.ShouldBe("Claimed");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunThatHasNoPlaceInTheSchedulerChangesNoListedRun()
    {
        await Admit();
        Answers(Guid.NewGuid(), "Waiting");

        await Sut().Claim(Request with { ExecutionId = Guid.NewGuid() }, TestContext.Current.CancellationToken);

        Listed().ClaimState.ShouldBeNull();
    }
}
