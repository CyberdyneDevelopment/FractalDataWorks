using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Deletes;
using Fdw.Commands.Data.SoftDeletes;
using Fdw.Commands.Data.Updates;
using Fdw.Commands.Data.Upserts;
using Fdw.Commands.Data.ValueSources;

namespace Fdw.Commands.Data.Tests.Expansions;

/// <summary>
/// A bulk command expands into the single command for each of its rows, which is what a connection with no bulk
/// mechanism for it runs.
/// </summary>
public sealed class CommandExpansionTests
{
    private static readonly IStorageContainer Container = new Mock<IStorageContainer>().Object;

    private static Dictionary<string, object?> Row(int id, string name) => new() { ["Id"] = id, ["Name"] = name };

    [Fact]
    public void ABulkUpsertExpandsToOneUpsertForEachRowWithTheSameOptions()
    {
        var options = new UpsertOptions(["Id"], ["Name"], ["Id", "Name"]);
        var command = new BulkUpsertCommand<Dictionary<string, object?>>([Row(1, "a"), Row(2, "b"), Row(3, "c")], options);

        var expansion = command.Expand(Container);

        expansion.HasSucceeded(out var expansionValue).ShouldBeTrue();
        var upserts = expansionValue!.Select(step => step.Command.ShouldBeOfType<UpsertCommand<Dictionary<string, object?>>>()).ToList();
        upserts.Count.ShouldBe(3);
        upserts.ShouldAllBe(upsert => ReferenceEquals(upsert.Options, options));
        upserts.Select(upsert => upsert.Data.Single()["Name"]).ShouldBe(["a", "b", "c"]);
    }

    [Fact]
    public void ABulkUpsertOfNoRowsExpandsToNothing()
    {
        var command = new BulkUpsertCommand<Dictionary<string, object?>>([], new UpsertOptions(["Id"], [], ["Id"]));

        command.Expand(Container).ShouldHaveSucceeded()!.ShouldBeEmpty();
    }

    [Fact]
    public void ABulkUpdateWithASelectionExpandsToUpdatesThatStateThatSelectionAndNoColumnList()
    {
        // FDW-8719: bulk and row-by-row follow one rule, so each row's update states the selection the bulk options state.
        var selection = UpdateFieldSelection.OfDatumTypes(UpdateNullHandlings.ByName("Skip"), "Descriptive");
        var command = new BulkUpdateCommand<Dictionary<string, object?>>([Row(1, "a"), Row(2, "b")], new BulkUpdateOptions(["Id"], selection));

        var expansion = command.Expand(Container);

        expansion.HasSucceeded(out var steps).ShouldBeTrue();
        var updates = steps.ShouldNotBeNull().Select(step => step.Command.ShouldBeOfType<UpdateCommand<Dictionary<string, object?>>>()).ToList();
        updates.Count.ShouldBe(2);
        updates.ShouldAllBe(update => ReferenceEquals(update.Selection, selection) && update.Sets == null);
    }

    [Fact]
    public void ABulkUpdateExpandsToOneUpdateForEachRowFilteredOnItsKey()
    {
        var command = new BulkUpdateCommand<Dictionary<string, object?>>([Row(1, "a"), Row(2, "b")], new BulkUpdateOptions(["Id"], ["Name"]));

        var expansion = command.Expand(Container);

        expansion.HasSucceeded(out var expansionValue).ShouldBeTrue();
        var updates = expansionValue!.Select(step => step.Command.ShouldBeOfType<UpdateCommand<Dictionary<string, object?>>>()).ToList();
        updates.Count.ShouldBe(2);
        var condition = updates[1].Filter!.Root.ShouldBeOfType<FilterCondition>();
        condition.PropertyName.ShouldBe("Id");
        condition.Value.ShouldBe(2);
        updates[1].Data["Name"].ShouldBe("b");
    }

    [Fact]
    public void ABulkUpdateWithTwoKeyColumnsFiltersOnBothTogether()
    {
        var command = new BulkUpdateCommand<Dictionary<string, object?>>([Row(1, "a")], new BulkUpdateOptions(["Id", "Name"], ["Extra"]));

        var group = command.Expand(Container).ShouldHaveSucceeded()!.Single().Command.ShouldBeOfType<UpdateCommand<Dictionary<string, object?>>>()
            .Filter!.Root.ShouldBeOfType<FilterGroup>();

        group.Operator.ShouldBe(LogicalOperator.And);
        group.Nodes.Select(node => ((FilterCondition)node).PropertyName).ShouldBe(["Id", "Name"]);
    }

    [Fact]
    public void ABulkUpdateWhoseRowLacksAKeyValueFailsNamingTheKey()
    {
        var command = new BulkUpdateCommand<Dictionary<string, object?>>([new Dictionary<string, object?> { ["Name"] = "a" }], new BulkUpdateOptions(["Id"], ["Name"]));

        var expansion = command.Expand(Container);

        expansion.IsFailure.ShouldBeTrue();
        expansion.CurrentMessage.ShouldNotBeNull().ShouldContain("Id");
    }

    [Fact]
    public void ABulkUpdateOfARowWithAnEntityReadsTheKeyFromItsProperty()
    {
        var command = new BulkUpdateCommand<Entity>([new Entity { Id = 7 }], new BulkUpdateOptions(["Id"], ["Name"]));

        command.Expand(Container).ShouldHaveSucceeded()!.Single().Command.ShouldBeOfType<UpdateCommand<Entity>>()
            .Filter!.Root.ShouldBeOfType<FilterCondition>().Value.ShouldBe(7);
    }

    [Fact]
    public void AnUpsertExpandsToADeleteByKeyAndAnInsertForEachRowAndOnlyTheInsertsCount()
    {
        var command = new UpsertCommand<Dictionary<string, object?>>([Row(1, "a"), Row(2, "b")], new UpsertOptions(["Id"], [], ["Id", "Name"]));

        var expansion = command.Expand(Container);

        expansion.HasSucceeded(out var expansionValue).ShouldBeTrue();
        var steps = expansionValue!;
        steps.Count.ShouldBe(4);
        steps[0].Command.ShouldBeOfType<DeleteCommand>().Filter!.Root.ShouldBeOfType<FilterCondition>().Value.ShouldBe(1);
        steps[1].Command.ShouldBeOfType<InsertCommand<Dictionary<string, object?>>>().Data.Single()["Name"].ShouldBe("a");
        steps[2].Command.ShouldBeOfType<DeleteCommand>().Filter!.Root.ShouldBeOfType<FilterCondition>().Value.ShouldBe(2);
        steps.Select(step => step.CountsAsAffected).ShouldBe([false, true, false, true]);
    }

    [Fact]
    public void AnUpsertWithVersioningIsRefusedBecauseDeletingWouldEraseHistory()
    {
        var options = new UpsertOptions(["Id"], [], ["Id", "Name"]) { Versioning = new VersioningOptions("From", "To") };

        var expansion = new UpsertCommand<Dictionary<string, object?>>([Row(1, "a")], options).Expand(Container);

        expansion.IsFailure.ShouldBeTrue();
        expansion.CurrentMessage.ShouldNotBeNull().ShouldContain("versioning");
    }

    [Fact]
    public void AnUpsertWithValueSourcesIsRefusedBecauseTheDatabaseSuppliesThem()
    {
        var options = new UpsertOptions(["Id"], [], ["Id", "Name"])
        {
            ValueSources = [new ColumnValueBinding("LoadedAt", new CurrentTimestampValueSource())],
        };

        var expansion = new UpsertCommand<Dictionary<string, object?>>([Row(1, "a")], options).Expand(Container);

        expansion.IsFailure.ShouldBeTrue();
        expansion.CurrentMessage.ShouldNotBeNull().ShouldContain("value sources");
    }

    [Fact]
    public void AnUpsertWhoseRowLacksAKeyValueFailsNamingTheKey()
    {
        var options = new UpsertOptions(["Id"], [], ["Id", "Name"]);

        var expansion = new UpsertCommand<Dictionary<string, object?>>([new Dictionary<string, object?> { ["Name"] = "a" }], options).Expand(Container);

        expansion.IsFailure.ShouldBeTrue();
        expansion.CurrentMessage.ShouldNotBeNull().ShouldContain("Id");
    }

    [Fact]
    public void AnUpsertIsRefusedWhenTheContainerHasAColumnTheRowsDoNotCarry()
    {
        var container = ContainerOf(("Id", false), ("Name", false), ("Notes", false));
        var options = new UpsertOptions(["Id"], [], ["Id", "Name"]);

        var expansion = new UpsertCommand<Dictionary<string, object?>>([Row(1, "a")], options).Expand(container);

        expansion.IsFailure.ShouldBeTrue();
        expansion.CurrentMessage.ShouldNotBeNull().ShouldContain("Notes");
    }

    [Fact]
    public void AColumnTheDatabaseProvidesDoesNotStopAnUpsertBeingComposed()
    {
        var container = ContainerOf(("Id", false), ("Name", false), ("CreatedAt", true));
        var options = new UpsertOptions(["Id"], [], ["Id", "Name"]);

        new UpsertCommand<Dictionary<string, object?>>([Row(1, "a")], options).Expand(container).IsSuccess.ShouldBeTrue();
    }

    private static IDataContainer ContainerOf(params (string Name, bool SystemProvided)[] columns)
    {
        var fields = columns.Select(column =>
        {
            var field = new Mock<IField>();
            field.Setup(f => f.Name).Returns(column.Name);
            field.Setup(f => f.IsSystemProvided).Returns(column.SystemProvided);
            return field.Object;
        }).ToList();
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns(fields);
        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Schema).Returns(schema.Object);
        return container.Object;
    }

    [Fact]
    public void BulkUpdateOptionsNeedAKeyColumnNamedOnce()
    {
        new BulkUpdateOptions(["Id"], ["Name"]).FirstProblem().ShouldBeNull();
        new BulkUpdateOptions([], ["Name"]).FirstProblem().ShouldNotBeNull();
        new BulkUpdateOptions(["Id", "id"], ["Name"]).FirstProblem().ShouldNotBeNull();
        new BulkUpdateOptions([" "], ["Name"]).FirstProblem().ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void BulkUpdateOptionsNeedAColumnToSetThatIsNotAKey()
    {
        new BulkUpdateOptions(["Id"], ["Id"]).FirstProblem().ShouldNotBeNull();
        new BulkUpdateOptions(["Id"], []).FirstProblem().ShouldNotBeNull();
        new BulkUpdateOptions(["Id"], ["Name", "name"]).FirstProblem().ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void BulkUpdateOptionsStageTheKeysThenTheColumnsTheySetLeavingAKeyOutOfTheSet()
    {
        var options = new BulkUpdateOptions(["Id"], ["Name", "id", "Status"]);

        options.SetColumns.ShouldBe(["Name", "Status"]);
        options.StagedColumns.ShouldBe(["Id", "Name", "Status"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ABulkUpdateThatSoftDeletesCarriesItOntoEveryUpdateItExpandsTo()
    {
        var soft = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.MarkerMatches)
        {
            FlagValue = true,
            Marker = new SoftDeleteMarker("Status", "closed"),
        };
        var command = new BulkUpdateCommand<Dictionary<string, object?>>([Row(1, "a"), Row(2, "b")], new BulkUpdateOptions(["Id"], ["Name"])) { SoftDelete = soft };

        command.Expand(Container).ShouldHaveSucceeded()!
            .Select(step => step.Command.ShouldBeOfType<UpdateCommand<Dictionary<string, object?>>>())
            .ShouldAllBe(update => ReferenceEquals(update.SoftDelete, soft));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ABulkDeleteExpandsToOneDeleteForEachRowFilteredOnItsKeyCarryingItsSoftDelete()
    {
        var soft = new SoftDeleteOptions("IsDeleted", SoftDeleteModes.MarkerMatches)
        {
            FlagValue = true,
            Marker = new SoftDeleteMarker("Status", "closed"),
        };
        var command = new BulkDeleteCommand<Dictionary<string, object?>>([Row(1, "a"), Row(2, "b")], new BulkDeleteOptions(["Id"])) { SoftDelete = soft };

        var deletes = command.Expand(Container).ShouldHaveSucceeded()!.Select(step => step.Command.ShouldBeOfType<DeleteCommand>()).ToList();

        deletes.Count.ShouldBe(2);
        deletes[1].Filter!.Root.ShouldBeOfType<FilterCondition>().Value.ShouldBe(2);
        deletes.ShouldAllBe(delete => ReferenceEquals(delete.SoftDelete, soft));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void BulkDeleteOptionsNeedAKeyColumnNamedOnce()
    {
        new BulkDeleteOptions(["Id"]).FirstProblem().ShouldBeNull();
        new BulkDeleteOptions([]).FirstProblem().ShouldNotBeNull();
        new BulkDeleteOptions(["Id", "id"]).FirstProblem().ShouldNotBeNull();
        new BulkDeleteOptions([" "]).FirstProblem().ShouldNotBeNull();
    }

    [Fact]
    public void TheBulkCommandsHaveTheirOwnCommandTypes()
    {
        new BulkUpsertCommand<Dictionary<string, object?>>([], new UpsertOptions(["Id"], [], ["Id"])).CommandType.ShouldBe("BulkUpsert");
        new BulkUpdateCommand<Dictionary<string, object?>>([], new BulkUpdateOptions(["Id"], ["Name"])).CommandType.ShouldBe("BulkUpdate");
        new BulkDeleteCommand<Dictionary<string, object?>>([], new BulkDeleteOptions(["Id"])).CommandType.ShouldBe("BulkDelete");
    }

    private sealed class Entity
    {
        public int Id { get; set; }
    }
}
