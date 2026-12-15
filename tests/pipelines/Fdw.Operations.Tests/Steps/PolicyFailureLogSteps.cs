using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Policies;
using Fdw.Results;
using Moq;
using Reqnroll;

namespace Fdw.Operations.Tests.Steps;

/// <summary>The steps of PolicyFailureLog.feature (FDW-8848, FDW-9493): a StopRun policy built over a logger that keeps every line.</summary>
[Binding]
internal sealed class PolicyFailureLogSteps
{
    private readonly CapturingLogger _logger = new();
    private StopRunPolicy? _policy;
    private IGenericResult? _acted;

    private static PolicyFiring<IEvaluationSubject> Firing(Guid? runId) =>
        new(new PipelineRun(Guid.NewGuid(), "Orders", Guid.NewGuid(), runId, DateTimeOffset.UnixEpoch, "Failed", null, null, null, null, null, null, null, null, string.Empty), "Runs", 1, new Dictionary<string, object?>(), "consecutiveFailures >= 3");

    private static StopRunPolicyConfiguration Configuration() => new() { Id = Guid.NewGuid(), Name = "Stop the run", Implementation = "StopRun" };

    [Given("a StopRun policy in a host that can stop runs")]
    public void AHostThatCanStopRuns() => _policy = new StopRunPolicy(Configuration(), new Mock<IRunStopper>().Object, _logger);

    [Given("a StopRun policy in a host that cannot stop runs")]
    public void AHostThatCannotStopRuns() => _policy = new StopRunPolicy(Configuration(), null, _logger);

    [When("it acts on a firing that carries no run")]
    public async Task ItActsWithNoRun() => _acted = await Assert.IsType<StopRunPolicy>(_policy).Act(Firing(null), TestContext.Current.CancellationToken);

    [When("it acts on a firing that carries a run")]
    public async Task ItActsWithARun() => _acted = await Assert.IsType<StopRunPolicy>(_policy).Act(Firing(Guid.NewGuid()), TestContext.Current.CancellationToken);

    [Then("it fails, and the line {string} is written")]
    public void ItFailsAndTheLineIsWritten(string code)
    {
        Assert.True(Assert.IsAssignableFrom<IGenericResult>(_acted).IsFailure);
        Assert.Contains(_logger.Entries, entry => string.Equals(entry.Event.Name, OperationsResultCodes.ByName(code).Code, StringComparison.Ordinal));
    }
}
