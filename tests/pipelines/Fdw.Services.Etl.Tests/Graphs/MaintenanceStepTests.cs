using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Graphs.Building;
using Fdw.Services.Etl.Tests.Pipelines;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Graphs;

/// <summary>
/// FDW-10373: the five maintenance steps. Each makes its command from its settings, a save refuses the settings a run could not use, a purge repeats until a
/// batch is not full, and the values a step leaves out come from its kind.
/// </summary>
[Trait("Category", "Etl.FDW10373")]
public sealed class MaintenanceStepTests
{
    private static PipelineComponentConfiguration Stored(string kind, Action<PipelineComponentConfiguration>? with = null)
    {
        var component = new PipelineComponentConfiguration { Name = "upkeep", ComponentType = kind, DataStoreName = "Warehouse" };
        with?.Invoke(component);
        return component;
    }

    private static PipelineComponentConfiguration Indexes(Action<PipelineComponentConfiguration>? with = null) => Stored("RebuildIndexes", component =>
    {
        component.AllTables = true;
        component.ReorganizePercent = 10;
        component.RebuildPercent = 30;
        component.MinimumPages = 1000;
        with?.Invoke(component);
    });

    private static PipelineComponentConfiguration Purge(Action<PipelineComponentConfiguration>? with = null) => Stored("PurgeRows", component =>
    {
        component.PathName = "dbo";
        component.ContainerName = "Orders";
        component.DateColumn = "PlacedOn";
        component.AgeDays = 90;
        with?.Invoke(component);
    });

    private static GraphPipelineConfiguration Graph(PipelineComponentConfiguration component)
    {
        var graph = GraphTestKit.Steps(component);
        graph.Implementation = "Maintenance";
        graph.Variables.Add(new PipelineVariableConfiguration { Name = "Deleted", DataType = "Int32", ValueText = "0" });
        graph.Variables.Add(new PipelineVariableConfiguration { Name = "Folder", DataType = "String", ValueText = "D:/logs" });
        return graph;
    }

    private static List<string> Problems(PipelineComponentConfiguration component) =>
        [.. GraphComponentValidator.Problems(Graph(component), [], NullLogger.Instance).Select(problem => problem.Reason)];

    private static FlowVariables Variables()
    {
        var variables = new FlowVariables();
        variables.Declare("Deleted", 0);
        variables.Declare("Folder", "D:/logs");
        return variables;
    }

    private static MaintenanceOutcome Outcome(long rows) => new([new MaintenanceAction("dbo.Orders", "deleted")], rows);

    // Builds the step from its settings as a run does, and runs it.
    private static async Task<IGenericResult> Run(PipelineComponentConfiguration component, ScriptingGateway fake, FlowVariables variables)
    {
        var built = ((MaintenanceFlowStepBuilderBase)FlowStepBuilders.ByName(component.ComponentType)).Create(component, [], GraphTestKit.Context(Graph(component), fake));
        built.IsSuccess.ShouldBeTrue(built.CurrentMessage);
        return await built.Value!.Run(GraphTestKit.StepContext(variables, new FlowRunTally(new FlowExecutor())), TestContext.Current.CancellationToken);
    }

    private static async Task<T> Made<T>(PipelineComponentConfiguration component) where T : IMaintenanceCommand
    {
        var fake = new ScriptingGateway([]);
        fake.Outcomes.Enqueue(Outcome(0));

        var ran = await Run(component, fake, Variables());

        ran.IsSuccess.ShouldBeTrue(ran.CurrentMessage);
        var (store, command) = fake.Maintained.ShouldHaveSingleItem();
        store.ShouldBe("Warehouse");
        return command.ShouldBeOfType<T>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void EveryMaintenanceStepIsAnActionOfTheMaintenanceTypeOnly()
    {
        var kinds = ComponentTypes.All().Where(kind => kind is IMaintenanceComponentType).ToList();

        kinds.Select(kind => kind.Name).ShouldBe(["BackUpLog", "CycleErrorLog", "PurgeRows", "RebuildIndexes", "UpdateStatistics"], ignoreOrder: true);
        kinds.ShouldAllBe(kind => kind.IsAction && kind is IDeclaresDefaults);
        kinds.Select(kind => FlowStepBuilders.ByName(kind.Name)).ShouldAllBe(builder => builder is MaintenanceFlowStepBuilderBase);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheIndexStepMakesItsCommandFromItsSettings()
    {
        var command = await Made<RebuildIndexesCommand>(Indexes(component =>
        {
            component.AllTables = null;
            component.MaintainedTables = "dbo.Orders\r\n  sales.Order.Lines \n\n";
            component.TimeoutSeconds = 45;
        }));

        command.AllTables.ShouldBeFalse();
        command.Tables.ShouldBe([new MaintainedObject("dbo", "Orders"), new MaintainedObject("sales", "Order.Lines")]);
        command.ReorganizePercent.ShouldBe(10);
        command.RebuildPercent.ShouldBe(30);
        command.MinimumPages.ShouldBe(1000);
        command.Timeout.ShouldNotBeNull().Length.ShouldBe(TimeSpan.FromSeconds(45L));
        command.Timeout.Owner.ShouldContain("upkeep");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheStatisticsAndErrorLogStepsMakeTheirCommands()
    {
        (await Made<UpdateStatisticsCommand>(Stored("UpdateStatistics", component => component.AllTables = true))).AllTables.ShouldBeTrue();
        (await Made<CycleErrorLogCommand>(Stored("CycleErrorLog"))).Procedure.ShouldBeNull();
        (await Made<CycleErrorLogCommand>(Stored("CycleErrorLog", component => component.ProcedureName = "ops.CycleLog"))).Procedure
            .ShouldBe(new MaintainedObject("ops", "CycleLog"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheDestinationOfALogBackupReadsItsVariablesWhenTheStepRuns() =>
        (await Made<BackUpLogCommand>(Stored("BackUpLog", component => component.BackupDestination = "{{Folder}}/sales.trn"))).Destination.ShouldBe("D:/logs/sales.trn");

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AStepWithoutATimeoutTakesTheDefaultOfItsKind()
    {
        var command = await Made<PurgeRowsCommand>(Purge());

        var defaults = ComponentTypes.ByName("PurgeRows").ShouldBeAssignableTo<IDeclaresDefaults>().ShouldNotBeNull().DeclaredDefaults;
        command.MostRows.ShouldBe(defaults[PurgeRowsComponentType.BatchSizeDefault]);
        command.Timeout.ShouldNotBeNull().Length.TotalSeconds.ShouldBe((int)defaults[MaintenanceComponentTypeBase.TimeoutSecondsDefault]);
        command.Timeout.Owner.ShouldContain("PurgeRows");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APurgeRepeatsWithOneCutoffUntilABatchIsNotFullAndKeepsTheTotal()
    {
        var fake = new ScriptingGateway([]);
        foreach (var rows in new long[] { 100, 100, 7 })
        {
            fake.Outcomes.Enqueue(Outcome(rows));
        }

        var variables = Variables();
        var earliest = DateTimeOffset.UtcNow.AddDays(-90);

        var ran = await Run(Purge(component => { component.BatchSize = 100; component.ResultVariable = "Deleted"; }), fake, variables);

        ran.IsSuccess.ShouldBeTrue(ran.CurrentMessage);
        fake.Maintained.Count.ShouldBe(3);
        var command = fake.Maintained[0].Command.ShouldBeOfType<PurgeRowsCommand>();
        fake.Maintained.ShouldAllBe(sent => ReferenceEquals(sent.Command, command));
        command.Table.ShouldBe(new MaintainedObject("dbo", "Orders"));
        command.Before.ShouldBeInRange(earliest, DateTimeOffset.UtcNow.AddDays(-90));
        variables.TryGet("Deleted", out var deleted).ShouldBeTrue();
        deleted.ShouldBe(207);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APurgeThatFailsAfterABatchFailsTheStepAndSaysHowManyRowsWereDeleted()
    {
        var fake = new ScriptingGateway([]);
        fake.Outcomes.Enqueue(Outcome(100));

        var ran = await Run(Purge(component => component.BatchSize = 100), fake, Variables());

        ran.IsFailure.ShouldBeTrue();
        fake.Maintained.Count.ShouldBe(2);
        ran.Messages.ShouldContain(message => message.Message.Contains("had deleted 100 row(s)", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AResultVariableThatIsNotDeclaredIsRefusedBeforeAnyRowIsDeleted()
    {
        var fake = new ScriptingGateway([]);

        var ran = await Run(Purge(component => component.ResultVariable = "Deleted"), fake, new FlowVariables());

        ran.IsFailure.ShouldBeTrue();
        fake.Maintained.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void SoundStepsAreSaved()
    {
        Problems(Indexes()).ShouldBeEmpty();
        Problems(Purge(component => { component.ResultVariable = "Deleted"; component.DateTimeZone = "America/Chicago"; })).ShouldBeEmpty();
        Problems(Stored("UpdateStatistics", component => component.MaintainedTables = "dbo.Orders")).ShouldBeEmpty();
        Problems(Stored("BackUpLog", component => component.BackupDestination = "{{Folder}}/sales.trn")).ShouldBeEmpty();
        Problems(Stored("CycleErrorLog")).ShouldBeEmpty();
    }

    public static TheoryData<string, PipelineComponentConfiguration, string> Refused => new()
    {
        { "all tables beside a list", Indexes(component => component.MaintainedTables = "dbo.Orders"), "also lists tables" },
        { "no table", Indexes(component => component.AllTables = null), "lists no table" },
        { "a table with no schema", Stored("UpdateStatistics", component => component.MaintainedTables = "Orders"), "table" },
        { "percents the wrong way round", Indexes(component => component.ReorganizePercent = 50), "reorganize" },
        { "no percent", Indexes(component => component.RebuildPercent = null), "rebuildPercent" },
        { "an age of no days", Purge(component => component.AgeDays = 0), "at least one day" },
        { "an age before the first date", Purge(component => component.AgeDays = int.MaxValue), "first date" },
        { "a time zone there is not", Purge(component => component.DateTimeZone = "Mars/Olympus"), "Mars/Olympus" },
        { "a batch of no rows", Purge(component => component.BatchSize = 0), "at least one" },
        { "a timeout of no time", Purge(component => component.TimeoutSeconds = 0), "timeout" },
        { "a result variable out of scope", Purge(component => component.ResultVariable = "Nowhere"), "Nowhere" },
        { "a destination variable out of scope", Stored("BackUpLog", component => component.BackupDestination = "{{Nowhere}}/a.trn"), "Nowhere" },
        { "a variable in a table list", Stored("UpdateStatistics", component => component.MaintainedTables = "dbo.{{Folder}}"), "Folder" },
        { "a setting of another kind", Stored("CycleErrorLog", component => component.AgeDays = 3), "ageDays" },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    [Trait("Priority", "P0")]
    public void AStepARunCouldNotUseIsNotSaved(string why, PipelineComponentConfiguration component, string text) =>
        Problems(component).ShouldContain(reason => reason.Contains(text, StringComparison.OrdinalIgnoreCase), why);
}
