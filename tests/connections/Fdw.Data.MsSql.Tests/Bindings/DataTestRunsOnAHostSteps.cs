using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.MsSql.Tests.RealMsSql;
using Fdw.Results;
using Fdw.Services.DataTests;
using Fdw.Services.DataTests.Configuration;
using Fdw.Services.DataTests.Runs;
using Reqnroll;
using Reqnroll.UnitTestProvider;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.Bindings;

/// <summary>The steps of DataTestRunsOnAHost.feature (FDW-9927), over <see cref="DataTestRunHarness"/>.</summary>
[Binding]
internal sealed class DataTestRunsOnAHostSteps(IUnitTestRuntimeProvider runtime)
{
    private const string Passing = """
        Feature: Data sets are there
          Scenario: Orders are there
            Given the data set "Orders"
            And the data set "Orders"
        """;

    private const string SecondStepFails = """
        Feature: Data sets are there
          Scenario: One is missing
            Given the data set "Orders"
            And the data set "Quotes"
            And the data set "Orders"
        """;

    private const string UndefinedStep = """
        Feature: Data sets are there
          Scenario: A step nobody reads
            Given the orders are fine
        """;

    private static DataTestSuiteDatabaseFixture? _database;

    private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _continue = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private DataTestRunHarness? _harness;
    private DataTestRuns? _runs;
    private IGenericResult<System.Collections.Generic.IReadOnlyList<DataTestUndefinedStep>>? _saved;
    private IGenericResult<Guid>? _submitted;
    private IGenericResult<DataTestRunReport>? _read;
    private string _suite = string.Empty;
    private Guid _run;
    private int _places = 4;
    private bool _wait;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DataTestRunHarness Harness => _harness.ShouldNotBeNull();

    [BeforeFeature("FDW-9927")]
    public static async Task CreateTheDatabase()
    {
        _database = new DataTestSuiteDatabaseFixture();
        await _database.InitializeAsync();
    }

    [AfterFeature("FDW-9927")]
    public static async Task DropTheDatabase()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    [BeforeScenario("FDW-9927")]
    public void Connect()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RealMsSqlFixture.ConnectionVariable)))
            runtime.TestIgnore($"Set {RealMsSqlFixture.ConnectionVariable} to run the scenarios that write to a scratch database.");
        _harness = new DataTestRunHarness(_database.ShouldNotBeNull());
    }

    [AfterScenario("FDW-9927")]
    public async Task EndTheRuns()
    {
        _continue.TrySetResult();
        if (_harness?.Host is { } host)
            await host.StopAsync(Ct);
    }

    [Given("a host that runs one data test run at once")]
    public void AHostThatRunsOneAtOnce() => _places = 1;

    [Given("data set reads that wait")]
    public void DataSetReadsThatWait() => _wait = true;

    [Given("a saved suite")]
    public async Task ASavedSuite() => _suite = await Harness.Save(Passing);

    [Given("a saved suite whose second step asks for a data set that does not exist")]
    public async Task ASuiteWhoseSecondStepFails() => _suite = await Harness.Save(SecondStepFails);

    [Given("a run of the suite that is running")]
    public async Task ARunThatIsRunning()
    {
        await Submit();
        _run = Succeeded(_submitted).Value;
        await _asked.Task.WaitAsync(Ct);
    }

    [Given("a run of the suite that has ended")]
    public async Task ARunThatHasEnded()
    {
        await Submit();
        _run = Succeeded(_submitted).Value;
        await DataTestRunHarness.Ended(_runs!, _run);
    }

    [When("a suite is saved with a step no keyword reads")]
    public async Task ASuiteIsSavedWithAnUndefinedStep()
    {
        var suite = Suite($"saved-{Guid.CreateVersion7():N}", UndefinedStep);
        _suite = suite.Name;
        _saved = await (await Harness.Suites()).SaveSuite(suite, Ct);
    }

    [When("new text is saved for that suite")]
    public async Task NewTextIsSaved()
        => DataTestRunHarness.Succeeds(await (await Harness.Suites()).SaveSuite(Suite(_suite, SecondStepFails), Ct));

    [When("a run of the suite is submitted")]
    public async Task ARunIsSubmitted()
    {
        await Submit();
        if (_submitted!.IsSuccess)
            _run = _submitted.Value;
    }

    [When("the data set reads continue")]
    public void TheReadsContinue() => _continue.TrySetResult();

    [When("the host stops")]
    public async Task TheHostStops()
    {
        var stopping = Harness.Host!.StopAsync(Ct);
        _continue.TrySetResult();
        await stopping;
    }

    [When("a caller of another tenant reads the run")]
    public async Task AnotherTenantReads()
        => _read = await (await Harness.Runs(_ => Task.CompletedTask, tenant: Guid.CreateVersion7())).Read(_run, Ct);

    [Then("the suite is saved")]
    public async Task TheSuiteIsSaved()
    {
        Succeeded(_saved);
        DataTestRunHarness.Succeeds(await (await Harness.Suites()).Get(_suite, Ct));
    }

    [Then("the answer holds that step's scenario, line and reason")]
    public void TheAnswerHoldsTheStep()
    {
        var step = Succeeded(_saved).Value!.ShouldHaveSingleItem();
        step.Scenario.ShouldBe("A step nobody reads");
        step.Line.ShouldBe(3);
        step.Text.ShouldBe("the orders are fine");
        step.Reason.ShouldNotBeNullOrWhiteSpace();
    }

    [Then("the suite holds the new text in one current version")]
    public async Task TheSuiteHoldsTheNewText()
    {
        var read = await (await Harness.Suites()).Get(_suite, Ct);
        DataTestRunHarness.Succeeds(read);
        read.Value.ShouldNotBeNull().FeatureText.ShouldBe(SecondStepFails);
        (await _database!.Rows("SELECT RowId FROM testing.DataTestSuite WHERE [Name] = @name AND IsCurrent = 1", ("@name", _suite))).Count.ShouldBe(1);
    }

    [Then("the run reads as {string}")]
    public async Task TheRunReadsAs(string state)
    {
        var read = await _runs!.Read(_run, Ct);
        DataTestRunHarness.Succeeds(read);
        read.Value!.State.Name.ShouldBe(state);
    }

    [Then("the run ends as {string}")]
    public async Task TheRunEndsAs(string state)
    {
        var ended = await DataTestRunHarness.Ended(_runs!, _run);
        ended.State.Name.ShouldBe(state);
        ended.SuiteName.ShouldBe(_suite);
    }

    [Then("its steps read as {string}")]
    public async Task ItsStepsReadAs(string outcomes)
    {
        var scenario = (await DataTestRunHarness.Ended(_runs!, _run)).Scenarios.ShouldHaveSingleItem();
        string.Join(", ", scenario.Steps.Select(step => step.Outcome)).ShouldBe(outcomes);
        scenario.Steps[1].Text.ShouldBe("the data set \"Quotes\"");
    }

    [Then("the reason of its failed step mentions {string}")]
    public async Task TheReasonMentions(string text)
    {
        var scenario = (await DataTestRunHarness.Ended(_runs!, _run)).Scenarios.ShouldHaveSingleItem();
        scenario.Steps.Single(step => string.Equals(step.Outcome, "Failed", StringComparison.Ordinal)).Reason.ShouldNotBeNull().ShouldContain(text);
    }

    [Then("the submit is refused")]
    public void TheSubmitIsRefused() => _submitted!.IsFailure.ShouldBeTrue();

    [Then("the suite has {int} recorded run(s)")]
    public async Task TheSuiteHasRuns(int count)
        => (await _database!.Rows("SELECT Id FROM ops.ExecutionItem WHERE ItemType = 'Test' AND [Name] = @name", ("@name", _suite))).Count.ShouldBe(count);

    [Then("the read fails")]
    public void TheReadFails() => _read!.IsFailure.ShouldBeTrue();

    private static DataTestSuiteImplementationConfiguration Suite(string name, string text)
        => new() { Name = name, Owner = "dana", FeatureText = text, Language = "en" };

    private static T Succeeded<T>(T? result)
        where T : class, IGenericResult
    {
        DataTestRunHarness.Succeeds(result.ShouldNotBeNull());
        return result!;
    }

    private async Task Submit()
    {
        _runs ??= await Harness.Runs(
            async _ =>
            {
                _asked.TrySetResult();
                if (_wait)
                    await _continue.Task;
            },
            places: _places);
        _submitted = await _runs.Submit(_suite, DataTestRunHarness.Trigger, Ct);
    }
}
