using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Abstractions.DataOptionRows;
using Fdw.Services.Data.DataOptionRows;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.DataOptionRows;

/// <summary>
/// FDW-5664: the option rows of a container live in the one options table the server settings name. Every read and write is
/// filtered by the request's data store and container and goes through the gateway set-based. An add and a remove are all or
/// nothing, a change sets only what it states, and each refusal answers its own code before anything is written.
/// </summary>
public sealed class DataOptionRowsTests
{
    private const string Store = "Places";
    private const string Path = "dbo";
    private const string Container = "Visits";
    private static readonly DataStoreTarget OptionsTable = new("ConfigStore", "dcfg", "DataOption");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task EveryOperationRefusesWhileTheOptionsTableIsNotNamed()
    {
        var fixture = new Fixture(settings: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [SettingDefinitions.DataOptionsDataStore] = "ConfigStore",
            [SettingDefinitions.DataOptionsContainer] = "DataOption",
        });
        var ct = TestContext.Current.CancellationToken;

        Refused(await fixture.Service.List(new DataOptionRowsQuery { Target = Target(), Skip = 0, Take = 10 }, ct), "DATA-121670");
        Refused(await fixture.Service.Add(Addition(Row("City", "Bern")), ct), "DATA-121670");
        Refused(await fixture.Service.Change(new DataOptionRowChange { Key = Key(Guid.CreateVersion7()), Active = false }, ct), "DATA-121670");
        Refused(await fixture.Service.Remove(new DataOptionRowsRemoval { Target = Target(), Ids = [Guid.CreateVersion7()] }, ct), "DATA-121670");
        fixture.Sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AListIsOnePageOfTheContainersRowsInColumnThenValueOrder()
    {
        var fixture = new Fixture(reads: [[Stored("City", "Bern"), Stored("City", "Bergen"), Stored("City", "Berlin")]]);

        var page = await fixture.Service.List(new DataOptionRowsQuery { Target = Target(), Column = "City", Skip = 4, Take = 2 }, TestContext.Current.CancellationToken);

        page.HasSucceeded(out var pageValue).ShouldBeTrue(page.CurrentMessage);
        pageValue!.Items.Count.ShouldBe(2);
        pageValue.HasMore.ShouldBeTrue();
        fixture.Targets.Single().ShouldBe(OptionsTable);
        var query = fixture.Sent.Single().ShouldBeOfType<QueryCommand<Dictionary<string, object?>>>();
        query.Paging!.Skip.ShouldBe(4);
        query.Paging.Take.ShouldBe(3);
        query.Ordering!.OrderedFields.Select(f => f.PropertyName).ShouldBe(["Column", "Value"]);
        Equalities(query.Filter).ShouldBe([("DataStore", Store), ("Container", Container), ("Column", "City")]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AnAddWritesEveryRowInOneInsertEachWithItsOwnId()
    {
        var fixture = new Fixture(reads: [[]]);

        var added = await fixture.Service.Add(Addition(Row("City", "Bern"), Row("city", "Bergen", option: "Exclude")), TestContext.Current.CancellationToken);

        added.HasSucceeded(out var addedValue).ShouldBeTrue(added.CurrentMessage);
        var insert = fixture.Sent.OfType<InsertCommand<Dictionary<string, object?>>>().ShouldHaveSingleItem();
        var rows = insert.Data.ToList();
        rows.Count.ShouldBe(2);
        rows.Select(r => (Guid)r["Id"]!).Distinct().Count().ShouldBe(2);
        rows.ShouldAllBe(r => (string)r["DataStore"]! == Store && (string)r["Container"]! == Container && (string)r["OptionType"]! == "SelectList");
        rows.Select(r => (string)r["Column"]!).ShouldBe(["City", "City"]);
        rows.Select(r => (string)r["Option"]!).ShouldBe(["Include", "Exclude"]);
        addedValue!.Select(r => r.Id).ShouldBe(rows.Select(r => (Guid)r["Id"]!));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AnOptionTypeDataOptionsDoesNotHaveRefusesTheWholeAddNamingTheRow()
    {
        var fixture = new Fixture(reads: [[]]);

        var added = await fixture.Service.Add(Addition(Row("City", "Bern"), Row("City", "Bergen", optionType: "Ranking")), TestContext.Current.CancellationToken);

        Refused(added, "DATAOPTION-31000");
        added.Messages.Select(m => m.Code).ShouldContain("DATA-21676");
        fixture.Sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AnOptionItsTypeDoesNotHaveIsRefused()
    {
        var fixture = new Fixture(reads: [[]]);

        Refused(await fixture.Service.Add(Addition(Row("City", "Bern", option: "Maybe")), TestContext.Current.CancellationToken), "DATAOPTION-30000");
        fixture.Sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AColumnTheContainerHasNotDiscoveredIsRefused()
    {
        var fixture = new Fixture(reads: [[]]);

        Refused(await fixture.Service.Add(Addition(Row("Country", "CH")), TestContext.Current.CancellationToken), "DATA-31670");
        fixture.Sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Api")]
    public async Task AnAddWithNoRowsAnEmptyValueOrNoActiveIsRefused()
    {
        var fixture = new Fixture(reads: [[]]);
        var ct = TestContext.Current.CancellationToken;

        Refused(await fixture.Service.Add(Addition(), ct), "DATA-21670");
        Refused(await fixture.Service.Add(Addition(Row("City", " ")), ct), "DATA-21671");
        Refused(await fixture.Service.Add(Addition(new NewDataOptionRow { Column = "City", Value = "Bern", OptionType = "SelectList", Option = "Include", Active = null }), ct), "DATA-21677");
        fixture.Sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task APairNamedTwiceInOneAddIsRefused()
    {
        var fixture = new Fixture(reads: [[]]);

        Refused(await fixture.Service.Add(Addition(Row("City", "Bern"), Row("CITY", "Bern", option: "Exclude")), TestContext.Current.CancellationToken), "DATA-21672");
        fixture.Sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task APairAlreadyStoredRefusesTheAddAndNothingIsWritten()
    {
        var fixture = new Fixture(reads: [[Stored("City", "Bern")]]);

        var added = await fixture.Service.Add(Addition(Row("City", "Bergen"), Row("City", "Bern")), TestContext.Current.CancellationToken);

        Refused(added, "DATA-41670");
        added.Messages.Select(m => m.Code).ShouldContain("DATA-21676");
        fixture.Sent.OfType<InsertCommand<Dictionary<string, object?>>>().ShouldBeEmpty();
        Equalities(fixture.Sent.OfType<QueryCommand<Dictionary<string, object?>>>().Single().Filter).ShouldBe([("DataStore", Store), ("Container", Container)]);
    }

    // FDW-7071: a cancel a refusal check receives reaches the caller as a cancel (Status.IsFailure false, code 10010), never as a refusal, and nothing is written.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnAddWhoseStoredPairsReadIsCancelledAnswersCancelledAndNothingIsWritten()
    {
        var fixture = new Fixture(reads: [null]);

        var added = await fixture.Service.Add(Addition(Row("City", "Bern")), TestContext.Current.CancellationToken);

        ShouldBeCancelled(added.WithoutValue());
        added.Messages.Select(m => m.Code).ShouldNotContain("DATA-41670");
        fixture.Sent.OfType<InsertCommand<Dictionary<string, object?>>>().ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnAddWhoseContainerFieldsReadIsCancelledAnswersCancelledAndNothingIsSent()
    {
        var fixture = new Fixture(containerCancelled: true);

        var added = await fixture.Service.Add(Addition(Row("City", "Bern")), TestContext.Current.CancellationToken);

        ShouldBeCancelled(added.WithoutValue());
        added.Messages.Select(m => m.Code).ShouldNotContain("DATA-31670");
        fixture.Sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChangeOfValueWhoseStoredPairsReadIsCancelledAnswersCancelledAndNothingIsUpdated()
    {
        var stored = Stored("City", "Bern");
        var fixture = new Fixture(reads: [[stored], null]);

        var changed = await fixture.Service.Change(new DataOptionRowChange { Key = Key((Guid)stored["Id"]!), Value = "Bergen" }, TestContext.Current.CancellationToken);

        ShouldBeCancelled(changed.WithoutValue());
        fixture.Sent.OfType<UpdateCommand<Dictionary<string, object?>>>().ShouldBeEmpty();
    }

    // A refusal keeps its own codes: a change to a value another row of the column has is the stored pair's refusal.
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChangeToAPairAlreadyStoredIsRefusedWithItsCodeAndNothingIsUpdated()
    {
        var stored = Stored("City", "Bern");
        var fixture = new Fixture(reads: [[stored], [Stored("City", "Bergen")]]);

        var changed = await fixture.Service.Change(new DataOptionRowChange { Key = Key((Guid)stored["Id"]!), Value = "Bergen" }, TestContext.Current.CancellationToken);

        Refused(changed, "DATA-41670");
        changed.Messages.Select(m => m.Code).ShouldNotContain("DATA-21676");
        fixture.Sent.OfType<UpdateCommand<Dictionary<string, object?>>>().ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AChangeSetsOnlyTheFieldsItStatesOnThatRowOfThatContainer()
    {
        var stored = Stored("City", "Bern");
        var fixture = new Fixture(reads: [[stored]], writes: [1]);

        var changed = await fixture.Service.Change(new DataOptionRowChange { Key = Key((Guid)stored["Id"]!), Option = "Exclude" }, TestContext.Current.CancellationToken);

        changed.HasSucceeded(out var changedValue).ShouldBeTrue(changed.CurrentMessage);
        changedValue!.Option.ShouldBe("Exclude");
        changedValue.Value.ShouldBe("Bern");
        var update = fixture.Sent.OfType<UpdateCommand<Dictionary<string, object?>>>().ShouldHaveSingleItem();
        update.Data.Keys.ShouldBe(["Option"]);
        update.Data["Option"].ShouldBe("Exclude");
        Equalities(update.Filter).ShouldBe([("DataStore", Store), ("Container", Container), ("Id", stored["Id"]!)]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AChangeOfARowTheContainerDoesNotHaveIsNotFound()
    {
        var fixture = new Fixture(reads: [[]]);

        Refused(await fixture.Service.Change(new DataOptionRowChange { Key = Key(Guid.CreateVersion7()), Active = false }, TestContext.Current.CancellationToken), "DATA-31671");
        fixture.Sent.OfType<UpdateCommand<Dictionary<string, object?>>>().ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Api")]
    public async Task AChangeOfNothingOrToAnEmptyValueIsRefused()
    {
        var fixture = new Fixture();
        var ct = TestContext.Current.CancellationToken;

        Refused(await fixture.Service.Change(new DataOptionRowChange { Key = Key(Guid.CreateVersion7()) }, ct), "DATA-21673");
        Refused(await fixture.Service.Change(new DataOptionRowChange { Key = Key(Guid.CreateVersion7()), Value = "" }, ct), "DATA-21674");
        fixture.Sent.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnIdTheContainerDoesNotHaveRefusesTheRemoveAndNothingIsRemoved()
    {
        var held = Stored("City", "Bern");
        var fixture = new Fixture(reads: [[held]]);

        var removed = await fixture.Service.Remove(new DataOptionRowsRemoval { Target = Target(), Ids = [(Guid)held["Id"]!, Guid.CreateVersion7()] }, TestContext.Current.CancellationToken);

        Refused(removed, "DATA-31672");
        fixture.Sent.OfType<DeleteCommand>().ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ARemoveDeletesEveryNamedRowInOneCommandOfThatContainer()
    {
        var first = Stored("City", "Bern");
        var second = Stored("City", "Bergen");
        var fixture = new Fixture(reads: [[first, second]], writes: [2]);

        var removed = await fixture.Service.Remove(new DataOptionRowsRemoval { Target = Target(), Ids = [(Guid)first["Id"]!, (Guid)second["Id"]!] }, TestContext.Current.CancellationToken);

        removed.HasSucceeded(out var removedValue).ShouldBeTrue(removed.CurrentMessage);
        removedValue.ShouldBe(2);
        var delete = fixture.Sent.OfType<DeleteCommand>().ShouldHaveSingleItem();
        delete.AllRows.ShouldBeFalse();
        Equalities(delete.Filter).ShouldBe([("DataStore", Store), ("Container", Container)]);
        Conditions(delete.Filter).Single(c => c.Operator.Name == "In").PropertyName.ShouldBe("Id");
    }

    [Fact]
    [Trait("Priority", "P2")]
    [Trait("Category", "Api")]
    public async Task ARemoveWithNoIdsIsRefused()
    {
        var fixture = new Fixture();

        Refused(await fixture.Service.Remove(new DataOptionRowsRemoval { Target = Target(), Ids = [] }, TestContext.Current.CancellationToken), "DATA-21675");
        fixture.Sent.ShouldBeEmpty();
    }

    private static void ShouldBeCancelled(Result result)
    {
        result.IsFailure.ShouldBeFalse(result.CurrentMessage);
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    private static void Refused<T>(Result<T> result, string code)
    {
        result.IsFailure.ShouldBeTrue();
        result.Messages.Select(m => m.Code).ShouldContain(code);
    }

    private static DataOptionRowsContainer Target() => new() { DataStore = Store, Path = Path, Container = Container };

    private static DataOptionRowKey Key(Guid id) => new() { Target = Target(), Id = id };

    private static DataOptionRowsAddition Addition(params NewDataOptionRow[] rows) => new() { Target = Target(), Rows = rows };

    private static NewDataOptionRow Row(string column, string value, string optionType = "SelectList", string option = "Include")
        => new() { Column = column, Value = value, OptionType = optionType, Option = option, Active = true };

    private static Dictionary<string, object?> Stored(string column, string value) => new(StringComparer.Ordinal)
    {
        ["Id"] = Guid.CreateVersion7(),
        ["DataStore"] = Store,
        ["Container"] = Container,
        ["Column"] = column,
        ["Value"] = value,
        ["OptionType"] = "SelectList",
        ["Option"] = "Include",
        ["Active"] = true,
    };

    private static List<(string Field, object Value)> Equalities(IFilterExpression? filter)
        => [.. Conditions(filter).Where(c => c.Operator.Name == "Equal").Select(c => (c.PropertyName, c.Value!))];

    private static IEnumerable<FilterCondition> Conditions(IFilterExpression? filter) => Flatten(filter?.Root);

    private static IEnumerable<FilterCondition> Flatten(IFilterNode? node) => node switch
    {
        FilterCondition condition => [condition],
        FilterGroup group => group.Nodes.SelectMany(Flatten),
        _ => [],
    };

    private sealed class Settings : IEffectiveSettingsProvider
    {
        private readonly IReadOnlyDictionary<string, string> _values;

        public Settings(IReadOnlyDictionary<string, string> values)
        {
            _values = values;
        }


        public Task<Result<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null, CancellationToken cancellationToken = default)
            => Task.FromResult(TryGetEffectiveValue<T>(settingName, out var value, tenantId, roleName)
                ? Result<StatedSetting<T>>.Succeeded(StatedSetting<T>.Of(value))
                : Result<StatedSetting<T>>.Succeeded(StatedSetting<T>.Nothing));

        public bool TryGetEffectiveValue<T>(string settingName, out T value, Guid? tenantId = null, string? roleName = null)
        {
            if (_values.TryGetValue(settingName, out var text) && text is T typed)
            {
                value = typed;
                return true;
            }

            value = default!;
            return false;
        }
    }

    private sealed class Fixture
    {
        // A null read is one the gateway answers as cancelled.
        private readonly Queue<IReadOnlyList<Dictionary<string, object?>>?> _reads;
        private readonly Queue<int> _writes;

        public Fixture(
            IReadOnlyList<IReadOnlyList<Dictionary<string, object?>>?>? reads = null,
            IReadOnlyList<int>? writes = null,
            IReadOnlyDictionary<string, string>? settings = null,
            bool containerCancelled = false)
        {
            _reads = new Queue<IReadOnlyList<Dictionary<string, object?>>?>(reads ?? []);
            _writes = new Queue<int>(writes ?? []);

            var field = new Mock<IField>(MockBehavior.Strict);
            field.Setup(f => f.Name).Returns("City");
            var schema = new Mock<IContainerSchema>(MockBehavior.Strict);
            schema.Setup(s => s.Fields).Returns([field.Object]);
            var container = new Mock<IDataContainer>(MockBehavior.Strict);
            container.Setup(c => c.Schema).Returns(schema.Object);
            var stores = new Mock<IDataStoreProvider>(MockBehavior.Strict);
            stores.Setup(s => s.Get(Store, Path, Container, It.IsAny<CancellationToken>())).ReturnsAsync(containerCancelled
                ? Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IDataContainer>()
                : Result<IDataContainer>.Succeeded(container.Object));

            var gateway = new Mock<IDataGateway>(MockBehavior.Strict);
            gateway.Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, target, _) => Record(command, target))
                .ReturnsAsync(() => _reads.Dequeue() is { } read
                    ? Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(read)
                    : Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IEnumerable<Dictionary<string, object?>>>());
            gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
                .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, target, _) => Record(command, target))
                .ReturnsAsync(() => Result<int>.Succeeded(_writes.Count > 0 ? _writes.Dequeue() : ((InsertCommand<Dictionary<string, object?>>)Sent[^1]).Data.Count()));
            var gateways = new Mock<IDataGatewayProvider>(MockBehavior.Strict);
            gateways.Setup(p => p.ByName(DataGatewayNames.Main)).Returns(gateway.Object);

            var tenant = new Mock<ITenantContext>(MockBehavior.Strict);
            tenant.Setup(t => t.TenantId).Returns(Guid.CreateVersion7());

            Service = new DataOptionRowService(
                NullLogger<DataOptionRowService>.Instance,
                gateways.Object,
                stores.Object,
                new Settings(settings ?? new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    [SettingDefinitions.DataOptionsDataStore] = OptionsTable.DataStore,
                    [SettingDefinitions.DataOptionsPath] = OptionsTable.Path!,
                    [SettingDefinitions.DataOptionsContainer] = OptionsTable.Container,
                }),
                tenant.Object);
        }

        public DataOptionRowService Service { get; }

        public List<IDataCommand> Sent { get; } = [];

        public List<DataStoreTarget> Targets { get; } = [];

        private void Record(IDataCommand command, DataStoreTarget target)
        {
            Sent.Add(command);
            Targets.Add(target);
        }
    }
}
