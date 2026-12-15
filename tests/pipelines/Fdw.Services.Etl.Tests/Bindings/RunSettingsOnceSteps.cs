using System;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Graphs;
using Reqnroll;
using Xunit;
using static Fdw.Services.Etl.Tests.Flow.FlowTestKit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of RunSettingsOnce.feature (FDW-9639): a run's start reads the stream's retention as a graph run's start does (RunStreamRetention), carries it on
/// the run's identity, and runs its steps through the real sequence of steps into a stream that keeps what each piece carried.
/// </summary>
[Binding]
internal sealed class RunSettingsOnceSteps
{
    private static readonly Guid Tenant = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid Person = Guid.Parse("88888888-8888-8888-8888-888888888888");

    private readonly RetentionSettings _settings = new();
    private readonly RetentionRecorder _stream = new();
    private readonly EventIdLog<GraphPipeline> _log = new();
    private IGenericResult<TimeSpan>? _start;

    [Given("the settings state that a run's stream keeps its pieces for {int} seconds")]
    public void TheSettingsStateARetention(int seconds) => _settings.RetentionSeconds = seconds;

    [Given("the settings state no retention for a run's stream")]
    public void TheSettingsStateNoRetention() => _settings.RetentionSeconds = null;

    [When("a run for a person starts")]
    public async Task ARunStarts() => _start = await RunStreamRetention.Read(_settings, Tenant, _log, TestContext.Current.CancellationToken);

    [When("a run for a person starts and runs the steps {string}")]
    public async Task ARunStartsAndRuns(string steps)
    {
        await ARunStarts();
        var retention = Assert.IsType<TimeSpan>(_start!.Value);
        var identity = new FlowRunIdentity(Guid.NewGuid(), Tenant, []) { PersonId = Person, StreamRetention = retention };
        var context = new FlowStepContext(new FlowVariables(), new FlowRunTally(new FlowExecutor()), Options(), null, identity, null, null, null, null, _stream);
        var ran = await FlowSequence.Run(
            [.. steps.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(name => new SucceedingStep(name))], context, TestContext.Current.CancellationToken);
        Assert.True(ran.IsSuccess, ran.CurrentMessage);
    }

    [Then("the settings were read once")]
    public void TheSettingsWereReadOnce() => Assert.Equal(1, _settings.Reads);

    [Then("the run's stream was given {int} pieces, each carrying a retention of {int} seconds")]
    public void ThePiecesCarriedTheRetention(int pieces, int seconds)
    {
        Assert.Equal(pieces, _stream.Carried.Count);
        Assert.All(_stream.Carried, carried => Assert.Equal(TimeSpan.FromSeconds(seconds), carried));
    }

    [Then("the run is refused naming {string}")]
    public void TheRunIsRefused(string setting)
    {
        var start = Assert.IsAssignableFrom<IGenericResult<TimeSpan>>(_start);
        Assert.True(start.IsFailure);
        Assert.Contains(setting, start.CurrentMessage, StringComparison.Ordinal);
    }

    [Then("the run said once that its stream's retention is not set")]
    public void TheRunSaidTheRetentionIsNotSet() => Assert.Equal(1, _log.CountOf(60375));
}
