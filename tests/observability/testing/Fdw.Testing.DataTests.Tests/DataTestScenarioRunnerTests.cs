using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Testing.DataTests.Tests;

/// <summary>FDW-9688: a scenario's steps run through the data gateway, and each step and scenario has an outcome.</summary>
public sealed class DataTestScenarioRunnerTests
{
    private const string Seed = """
        Given a scratch container "Seed" with these rows
          | Id | Price  | Region | Code | SoldOn     |
          | 1  | 12.50  | west   | 7    | 2026-01-02 |
          | 2  | 100.01 | east   | 8    | 2026-02-03 |
          | 3  | 0      |        | 9    | 2026-03-04 |
        """;

    private readonly Mock<IDataGateway> _gateway = new(MockBehavior.Strict);
    private readonly Mock<IDataSetConfigurationProvider> _dataSets = new(MockBehavior.Strict);
    private readonly Mock<IConnectionConfigurationProvider> _connections = new(MockBehavior.Strict);
    private readonly List<IDataCommand> _reads = [];
    private readonly StoppedClock _clock = new();

    // "Orders" is there for every test; a test that wants another answer sets it up again.
    public DataTestScenarioRunnerTests() =>
        _dataSets.Setup(provider => provider.Get("Orders", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataSetImplementationConfiguration>.Success(
                new SimpleDataSetConfiguration { Name = "Orders", Fields = [new DataSetFieldConfiguration { Name = "Region" }, new DataSetFieldConfiguration { Name = "team.abbreviation" }] }));

    [Fact]
    public async Task AScenarioWhoseStepsAllHoldPasses()
    {
        DataSetExists("Orders");
        Holds(2);

        var result = await RunOne("""
            Given the data set "Orders"
            Then "Orders" holds exactly 2 rows
            """);

        result.Outcome.Name.ShouldBe(ScenarioOutcomes.Passed.Name);
        result.Steps.Select(step => step.Outcome.Name).ShouldBe(["Passed", "Passed"]);
    }

    [Fact]
    public async Task AStepThatDoesNotHoldFailsTheScenarioAndTheRestAreSkipped()
    {
        DataSetExists("Orders");
        Holds(3);

        var result = await RunOne("""
            Given the data set "Orders"
            Then "Orders" holds at most 2 rows
            And "Orders" holds at least 1 row
            """);

        result.Outcome.Name.ShouldBe("Failed");
        result.Steps.Select(step => step.Outcome.Name).ShouldBe(["Passed", "Failed", "Skipped"]);
        result.Steps[1].Reason.ShouldNotBeNull().ShouldContain("holds 3 row(s)");
    }

    [Fact]
    public async Task ADataSetThatDoesNotExistFails()
    {
        _dataSets.Setup(provider => provider.Get("Nothing", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataSetImplementationConfiguration>.Success(null!));

        var result = await RunOne("Given the data set \"Nothing\"");

        result.Outcome.Name.ShouldBe("Failed");
        result.Steps[0].Reason.ShouldNotBeNull().ShouldContain("Nothing");
    }

    [Fact]
    public async Task NoRowsMatchFailsWhenARowMatchesAndReadsWithTheFilter()
    {
        Holds(1);

        var result = await RunOne("Then no rows of \"Orders\" match Region == null");

        result.Outcome.Name.ShouldBe("Failed");
        ((QueryCommand<Dictionary<string, object?>>)_reads.Single()).Filter.ShouldNotBeNull();
    }

    [Fact]
    public async Task NoRowsMatchPassesWhenNoRowMatches()
    {
        Holds(0);

        var result = await RunOne("Then no rows of \"Orders\" match Region == null");

        result.Outcome.Name.ShouldBe("Passed");
    }

    [Fact]
    public async Task AFilterThatCannotBeReadFailsWithoutAReadOfTheDataSet()
    {
        var result = await RunOne("Then no rows of \"Orders\" match Region IS NULL");

        result.Outcome.Name.ShouldBe("Failed");
        _reads.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("team.abbreviation == \"ZZ\"", "ZZ")]
    [InlineData("(team.abbreviation == ZZ)", "ZZ")]
    [InlineData("team.abbreviation == null", null)]
    public async Task AFilterReadsADataSetFieldWithADotInItsName(string filter, string? value)
    {
        Holds(0);

        var result = await RunOne("Then no rows of \"Orders\" match " + filter);

        result.Outcome.Name.ShouldBe("Passed", result.Steps[0].Reason);
        var condition = ((IQueryCommand)_reads.ShouldHaveSingleItem()).Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterCondition>();
        condition.PropertyName.ShouldBe("team.abbreviation");
        condition.Value.ShouldBe(value);
    }

    [Theory]
    [InlineData("team.colour")]
    [InlineData("Team.Abbreviation")]
    public async Task ADottedNameTheDataSetDoesNotHaveFailsWithoutARead(string field)
    {
        var result = await RunOne("Then no rows of \"Orders\" match " + field + " == red");

        result.Outcome.Name.ShouldBe("Failed");
        result.Steps[0].Reason.ShouldNotBeNull().ShouldContain($"'{field}' is not a field name");
        _reads.ShouldBeEmpty();
    }

    [Fact]
    public async Task AFilterOverADataSetThatDoesNotExistFailsWithoutARead()
    {
        NoDataSet("Nothing");

        var result = await RunOne("Then no rows of \"Nothing\" match Region == west");

        result.Steps[0].Reason.ShouldNotBeNull().ShouldContain("'Nothing' does not exist");
        _reads.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("ZZ", "Passed")]
    [InlineData("KC", "Failed")]
    public async Task AFilterReadsAScratchColumnWithADotInItsName(string value, string outcome)
    {
        NoDataSet("Teams");

        var result = await RunOne(
            "Given a scratch container \"Teams\" with these rows\n| team.abbreviation |\n| KC |\nThen no rows of \"Teams\" match team.abbreviation == " + value);

        result.Outcome.Name.ShouldBe(outcome, result.Steps[1].Reason);
    }

    [Fact]
    public async Task AStepNoKeywordReadsIsUndefinedAndNothingAfterItRuns()
    {
        var result = await RunOne("""
            Given the moon is full
            Then "Orders" holds exactly 2 rows
            """);

        result.Outcome.Name.ShouldBe("Undefined");
        result.Steps.Select(step => step.Outcome.Name).ShouldBe(["Undefined", "Skipped"]);
        _reads.ShouldBeEmpty();
    }

    [Fact]
    public async Task AStepWithNoExecutorIsUndefinedAndSaysSo()
    {
        var result = await RunOne("When the pipeline \"Load\" has run");

        result.Outcome.Name.ShouldBe("Undefined");
        result.Steps[0].Reason.ShouldNotBeNull().ShouldContain("DataTestPipelineRunStep");
    }

    [Fact]
    public async Task EachExamplesRowOfAnOutlineHasItsOwnOutcome()
    {
        Holds(2);
        var pickles = Read("""
            Feature: f
              Scenario Outline: rows
                Then "Orders" holds exactly <count> rows
                Examples:
                  | count |
                  | 2     |
                  | 5     |
            """);

        var outcomes = new List<string>();
        foreach (var pickle in pickles)
            outcomes.Add((await DataTestScenarioRunner.Run(pickle, Context(), TestContext.Current.CancellationToken)).Outcome.Name);

        outcomes.ShouldBe(["Passed", "Failed"]);
    }

    [Fact]
    public async Task ACancelledRunStops()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var pickle = Read("Feature: f\n  Scenario: s\n    Then \"Orders\" holds exactly 2 rows\n").Single();

        await Should.ThrowAsync<OperationCanceledException>(() => DataTestScenarioRunner.Run(pickle, Context(), cancelled.Token));
        _reads.ShouldBeEmpty();
    }

    [Fact]
    public void EachStepTypeHasOneExecutor()
    {
        var types = DataTestStepExecutors.All().Select(executor => executor.StepType).ToList();

        types.ShouldBe(
            [
                typeof(DataTestDataSetStep), typeof(DataTestRowCountStep), typeof(DataTestNoRowsMatchStep), typeof(DataTestNoRepeatedValuesStep),
                typeof(DataTestParameterStep), typeof(DataTestConnectionStep), typeof(DataTestScratchContainerStep),
                typeof(DataTestNoEmptyFieldStep), typeof(DataTestReferencedValuesStep),
            ], ignoreOrder: true);
    }

    [Fact]
    public async Task EachStepHoldsWhenItWasReachedAndHowLongItRanByTheRunsClock()
    {
        _dataSets.Setup(provider => provider.Get("Orders", It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                _clock.Advance(TimeSpan.FromSeconds(2));
                return Task.FromResult<IGenericResult<IDataSetImplementationConfiguration>>(
                    GenericResult<IDataSetImplementationConfiguration>.Success(Mock.Of<IDataSetImplementationConfiguration>()));
            });
        Holds(1);

        var result = await RunOne("    Given the data set \"Orders\"\n    Then \"Orders\" holds exactly 2 rows\n    Then \"Orders\" holds exactly 1 rows\n");

        result.Steps.Select(step => step.StartedAt).ShouldBe(
            [DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(2), DateTimeOffset.UnixEpoch.AddSeconds(2)]);
        result.Steps.Select(step => step.Duration).ShouldBe([TimeSpan.FromSeconds(2), TimeSpan.Zero, TimeSpan.Zero]);
    }

    [Theory]
    [InlineData("west", "west")]
    [InlineData("7", 7L)]
    [InlineData("true", true)]
    public async Task AFilterReadsTheValueTheScenarioGives(string given, object sent)
    {
        Holds(0);

        var result = await RunOne($$$"""
                Given a parameter "Region" is "{{{given}}}"
                Then no rows of "Orders" match Region == {{Region}}
            """);

        result.Outcome.Name.ShouldBe("Passed", result.Steps[^1].Reason);
        FilterValue(_reads.ShouldHaveSingleItem()).ShouldBe(sent);
    }

    [Fact]
    public async Task AParameterTheScenarioDoesNotGiveFailsTheStepBeforeAnyRead()
    {
        var result = await RunOne("    Then no rows of \"Orders\" match Region == {{Region}}\n");

        result.Outcome.Name.ShouldBe("Failed");
        result.Steps[0].Reason.ShouldNotBeNull().ShouldContain("Region");
        _reads.ShouldBeEmpty();
    }

    // A value that could change what the filter means is refused, never placed.
    [Fact]
    public async Task AValueThatCouldChangeTheFilterFailsTheStepThatReadsIt()
    {
        var result = await RunOne("""
                Given a parameter "Region" is "west OR 1 == 1"
                Then no rows of "Orders" match Region == {{Region}}
            """);

        result.Steps.Select(step => step.Outcome.Name).ShouldBe(["Passed", "Failed"]);
        _reads.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Region", "region", "already gives")]
    [InlineData("Region", "Sales region", "No filter can refer")]
    public async Task AParameterGivenTwiceOrThatNoFilterCanReferToFails(string first, string second, string reason)
    {
        var result = await RunOne($"    Given a parameter \"{first}\" is \"a\"\n    And a parameter \"{second}\" is \"b\"\n");

        result.Steps.Select(step => step.Outcome.Name).ShouldBe(["Passed", "Failed"]);
        result.Steps[1].Reason.ShouldNotBeNull().ShouldContain(reason);
    }

    // One context serves a whole run, so a value must end with the scenario that gave it.
    [Fact]
    public async Task AParameterEndsWithItsScenario()
    {
        Holds(0);
        var context = Context();
        var outcomes = new List<string>();
        foreach (var pickle in Read("""
            Feature: f
              Scenario Outline: gives it
                Given a parameter "Region" is "<region>"
                Then no rows of "Orders" match Region == {{Region}}
                Examples:
                  | region |
                  | west   |
                  | east   |
              Scenario: does not
                Then no rows of "Orders" match Region == {{Region}}
            """))
            outcomes.Add((await DataTestScenarioRunner.Run(pickle, context, TestContext.Current.CancellationToken)).Outcome.Name);

        outcomes.ShouldBe(["Passed", "Passed", "Failed"]);
        _reads.Select(FilterValue).ShouldBe(["west", "east"]);
    }

    [Fact]
    public async Task AConfiguredConnectionPasses()
    {
        _connections.Setup(provider => provider.Get("Warehouse", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(Mock.Of<IConnectionImplementationConfiguration>()));

        (await RunOne("Given the connection \"Warehouse\"")).Outcome.Name.ShouldBe("Passed");
    }

    // The gateway is strict and holds no read, so a step that went on through another connection would throw.
    [Fact]
    public async Task AConnectionThatIsNotConfiguredFailsAndNothingIsRead()
    {
        _connections.Setup(provider => provider.Get("MissingDb", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(null!));

        var result = await RunOne("""
            Given the connection "MissingDb"
            Then "Orders" holds at least 1 row
            """);

        result.Outcome.Name.ShouldBe("Failed");
        result.Steps.Select(step => step.Outcome.Name).ShouldBe(["Failed", "Skipped"]);
        result.Steps[0].Reason.ShouldNotBeNull().ShouldContain("The connection 'MissingDb' is not configured");
    }

    [Fact]
    public async Task AConnectionThatCannotBeReadKeepsItsOwnReason()
    {
        _connections.Setup(provider => provider.Get("Warehouse", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Failure(new GenericMessage("the store is down")));

        (await RunOne("Given the connection \"Warehouse\"")).Steps[0].Reason.ShouldNotBeNull().ShouldContain("the store is down");
    }

    // The gateway is strict and holds nothing, so a read or a write that reached it would throw.
    [Theory]
    [InlineData("\"Seed\" holds exactly 3 rows", "Passed")]
    [InlineData("\"Seed\" holds exactly 2 rows", "Failed")]
    [InlineData("no rows of \"Seed\" match Price < 0", "Passed")]
    [InlineData("no rows of \"Seed\" match Price > 100", "Failed")]
    [InlineData("no rows of \"seed\" match price > 100", "Failed")]
    [InlineData("no rows of \"Seed\" match Region == null", "Failed")]
    [InlineData("no rows of \"Seed\" match Code == 7", "Failed")]
    [InlineData("no rows of \"Seed\" match SoldOn < 2026-01-01", "Passed")]
    [InlineData("no rows of \"Seed\" match Region == 'north'", "Passed")]
    public async Task AScratchContainersRowsAreReadByItsName(string then, string outcome)
    {
        NoDataSet("Seed");

        var result = await RunOne(Seed + "\nThen " + then);

        result.Outcome.Name.ShouldBe(outcome, result.Steps[1].Reason);
        result.Steps[0].Outcome.Name.ShouldBe("Passed");
        _reads.ShouldBeEmpty();
    }

    [Fact]
    public async Task AFilterOnAColumnTheScratchContainerLacksFails()
    {
        NoDataSet("Seed");

        var result = await RunOne(Seed + "\nThen no rows of \"Seed\" match Regoin == 'west'");

        result.Steps[1].Outcome.Name.ShouldBe("Failed");
        result.Steps[1].Reason.ShouldNotBeNull().ShouldContain("no field 'Regoin'");
    }

    [Fact]
    public async Task AScratchContainerCannotHideADataSet()
    {
        DataSetExists("Seed");

        var result = await RunOne(Seed + "\nThen \"Seed\" holds exactly 3 rows");

        result.Steps.Select(step => step.Outcome.Name).ShouldBe(["Failed", "Skipped"]);
        result.Steps[0].Reason.ShouldNotBeNull().ShouldContain("a data set has it");
    }

    [Theory]
    [InlineData(Seed + "\n" + Seed, "already gives the scratch container 'Seed'")]
    [InlineData("Given a scratch container \"Seed\" with these rows\n| Id | id |\n| 1 | 2 |", "has the column 'id' twice")]
    public async Task AScratchContainerIsRefused(string steps, string reason)
    {
        NoDataSet("Seed");

        var result = await RunOne(steps);

        result.Outcome.Name.ShouldBe("Failed");
        result.Steps[^1].Reason.ShouldNotBeNull().ShouldContain(reason);
    }

    // A header alone is a container with no rows.
    [Fact]
    public async Task AScratchContainerMayHaveNoRows()
    {
        NoDataSet("Seed");

        (await RunOne("Given a scratch container \"Seed\" with these rows\n| Id |\nThen \"Seed\" holds exactly 0 rows")).Outcome.Name.ShouldBe("Passed");
    }

    // One context serves a whole run and two runs may share a host: neither sees the other's rows, and none are left behind.
    [Fact]
    public async Task AScratchContainerBelongsToItsScenario()
    {
        NoDataSet("Seed");
        Holds(0);
        var context = Context();
        var given = Read("Feature: f\n  Scenario: gives it\n" + Seed + "\nThen \"Seed\" holds exactly 3 rows").Single();
        var other = Read("Feature: f\n  Scenario: does not\nThen \"Seed\" holds exactly 0 rows").Single();
        var token = TestContext.Current.CancellationToken;

        var both = await Task.WhenAll(DataTestScenarioRunner.Run(given, context, token), DataTestScenarioRunner.Run(given, context, token));
        both.Select(result => result.Outcome.Name).ShouldBe(["Passed", "Passed"]);
        _reads.ShouldBeEmpty();

        (await DataTestScenarioRunner.Run(other, context, token)).Outcome.Name.ShouldBe("Passed");
        _reads.Count.ShouldBe(1);
    }

    private void NoDataSet(string name) =>
        _dataSets.Setup(provider => provider.Get(name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataSetImplementationConfiguration>.Success(null!));

    private static object? FilterValue(IDataCommand read) =>
        ((IQueryCommand)read).Filter.ShouldNotBeNull().Root.ShouldBeOfType<FilterCondition>().Value;

    private DataTestRunContext Context() => new(_gateway.Object, _dataSets.Object, _connections.Object, _clock);

    private async Task<DataTestScenarioResult> RunOne(string steps)
    {
        var pickle = Read("Feature: f\n  Scenario: s\n" + steps).Single();
        return await DataTestScenarioRunner.Run(pickle, Context(), TestContext.Current.CancellationToken);
    }

    private static IReadOnlyList<DataTestPickle> Read(string feature)
    {
        var vocabulary = DataTestVocabulary.FromKeywords(NullLogger.Instance);
        vocabulary.IsSuccess.ShouldBeTrue(vocabulary.CurrentMessage);
        var document = DataTestFeatureReader.Read(
            vocabulary.Value!, new DataTestSource("run.feature", feature, "en"), NullLogger.Instance);
        document.IsSuccess.ShouldBeTrue(document.CurrentMessage);
        return document.Value!.Pickles;
    }

    private void DataSetExists(string name) =>
        _dataSets.Setup(provider => provider.Get(name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataSetImplementationConfiguration>.Success(Mock.Of<IDataSetImplementationConfiguration>()));

    private void Holds(int rows) =>
        _gateway.Setup(gateway => gateway.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<DataSetTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataSetTarget _, CancellationToken _) =>
            {
                _reads.Add(command);
                return Task.FromResult<IGenericResult<IRecordSource<DataRecord>>>(
                    GenericResult<IRecordSource<DataRecord>>.Success(new RowsRecordSource(rows)));
            });

    // A clock that moves only when a test moves it.
    private sealed class StoppedClock : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UnixEpoch;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;

        public override long GetTimestamp() => _now.Ticks;
    }
}
