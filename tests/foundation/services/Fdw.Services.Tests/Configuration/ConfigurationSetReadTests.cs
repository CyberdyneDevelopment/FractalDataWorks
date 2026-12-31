using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using static Fdw.Services.Tests.Configuration.RecursiveCascadeSaveTests;

namespace Fdw.Services.Tests.Configuration;

/// <summary>
/// A list of configuration rows is read as a set: the implementation rows and each child table once per level, whatever the number of rows (FDW-3906).
/// </summary>
/// <remarks>
/// Why a counting store: the defect was the number of statements, not the answer. A list of three thousand data sets ran a statement for each row's
/// implementation and one for each child collection of each row, which took minutes. These tests hold the number of statements to the number of
/// tables, and the answer to what a read of each row alone gave.
/// </remarks>
[Collection(nameof(ServicesTestCollection))]
public sealed class ConfigurationSetReadTests
{
    private const int Levels = ConfigurationLevels.WholeAggregate;

    // The most keys one statement carries in the test that reads past it; the gateway provider states it, so a set one larger is read in two.
    private const int SmallKeyChunkSize = 4;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Performance")]
    public async Task AListReadsEachTableOnceWhateverTheNumberOfRows()
    {
        // Operations hang from two of the roots, so the mappings level has rows to read under; a level whose parents have none is not read.
        var store = new SetStore().WithRoots(3);
        store.Gateway.Add("TestOp", Row(21, "TestRootRowId", 11, "op1a"), Row(22, "TestRootRowId", 11, "op1b"), Row(23, "TestRootRowId", 12, "op2"));

        var result = await store.Domain.Get(Levels, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Count.ShouldBe(3);
        store.Gateway.Reads("TestRoot").ShouldBe(1);
        store.Gateway.Reads("TestOp").ShouldBe(1);
        store.Gateway.Reads("TestMap").ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Performance")]
    public async Task ASingleReadByNameReadsEachTableOnceWhateverTheNumberOfChildren()
    {
        // FDW-4254: one row with many descendants. Read row by row, this made a statement for each operation's mappings (a datastore of 500
        // containers made ~2470 statements, FDW-4252); the cascade of one row is the set read of a set of one, so it is a statement per table.
        const int operations = 25;
        var store = new SetStore().WithRoots(1);
        for (var i = 0; i < operations; i++)
        {
            store.Gateway.Add("TestOp", Row(100 + i, "TestRootRowId", 11, $"op{i}"));
            store.Gateway.Add("TestMap", Row(200 + 2 * i, "TestOpRowId", 100 + i, $"m{i}a"), Row(201 + 2 * i, "TestOpRowId", 100 + i, $"m{i}b"));
        }

        var result = await store.Domain.Get("root1", Levels, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var root = resultValue.ShouldBeOfType<TestRootConfiguration>();
        root.Operations.Count.ShouldBe(operations);
        root.Operations.ShouldAllBe(op => op.Mappings.Count == 2);
        store.Gateway.Reads("TestRoot").ShouldBe(1);
        store.Gateway.Reads("TestOp").ShouldBe(1);
        store.Gateway.Reads("TestMap").ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Performance")]
    public async Task ANarrowedReadLoadsOnlyTheNamedRowsAndTheChildrenOfThose()
    {
        // FDW-4328: a command that names two containers of a store of 500 reads those and what hangs from them, not the other 498.
        var store = new SetStore().WithRoots(1);
        store.Gateway.Add("TestOp", Row(21, "TestRootRowId", 11, "op1a"), Row(22, "TestRootRowId", 11, "op1b"), Row(23, "TestRootRowId", 11, "op1c"));
        store.Gateway.Add("TestMap", Row(31, "TestOpRowId", 21, "m1a"), Row(32, "TestOpRowId", 22, "m1b"), Row(33, "TestOpRowId", 23, "m1c"));
        var narrowing = new ChildNarrowing(typeof(TestOpConfiguration), "Name", ["op1a", "op1c"]);

        var result = await store.Domain.Get("root1", Levels, narrowing, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var root = resultValue.ShouldBeOfType<TestRootConfiguration>();
        root.Operations.Select(op => op.Name).OrderBy(name => name, StringComparer.Ordinal).ShouldBe(["op1a", "op1c"]);
        root.Operations.SelectMany(op => op.Mappings).Select(map => map.Name).OrderBy(name => name, StringComparer.Ordinal).ShouldBe(["m1a", "m1c"]);
        store.Gateway.Reads("TestRoot").ShouldBe(1);
        store.Gateway.Reads("TestOp").ShouldBe(1);
        store.Gateway.Reads("TestMap").ShouldBe(1);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData(99, "of the added row")]
    [InlineData(5, "of the first row")]
    public async Task AMemberWithTwoCurrentRowsIsRefusedAloneAndListedFromItsNewestRow(int addedRow, string expected)
    {
        var store = new SetStore().WithRoots(2);
        var logger = new Mock<ILogger<ImplementationProviderBase<TestRootConfiguration, ITestRootImplementationConfiguration>>>();
        logger.Setup(l => l.IsEnabled(LogLevel.Error)).Returns(true);
        store.Domain.Register("Default", new TestRootImplementationProvider(new Gateways(store.Gateway, 1000), logger.Object));
        store.Gateway.Add("TestRoot", Row(addedRow, "TestRootDomainRowId", 1, "added"));
        store.Gateway.Add("TestOp", Row(21, "TestRootRowId", 11, "of the first row"), Row(22, "TestRootRowId", addedRow, "of the added row"));

        var single = await store.Domain.Get(store.DomainIds[0], Levels, TestContext.Current.CancellationToken);
        var named = await store.Domain.Get("root1", Levels, TestContext.Current.CancellationToken);
        var other = await store.Domain.Get(store.DomainIds[1], Levels, TestContext.Current.CancellationToken);
        var listed = await store.Domain.Get(Levels, TestContext.Current.CancellationToken);

        single.IsFailure.ShouldBeTrue();
        single.Messages.OfType<IClientMessage>().ShouldBeEmpty("the answer names nothing of the store");
        named.IsFailure.ShouldBeTrue();
        other.IsSuccess.ShouldBeTrue(other.CurrentMessage);
        var members = listed.ShouldHaveSucceeded();
        members.Count.ShouldBe(2);
        members.OfType<TestRootConfiguration>().SelectMany(root => root.Operations).ShouldHaveSingleItem().Name.ShouldBe(expected);
        logger.Verify(
            l => l.Log(
                LogLevel.Error, It.Is<EventId>(e => e.Id == 91067), It.Is<It.IsAnyType>((state, _) => NamesTheRows(state.ToString()!, store.DomainIds[0], addedRow)),
                It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Exactly(3));
    }

    private static bool NamesTheRows(string line, Guid member, int added)
        => line.Contains("TestRoot", StringComparison.Ordinal) && line.Contains(member.ToString(), StringComparison.Ordinal)
            && line.Contains($"rows {Math.Min(added, 11)}, {Math.Max(added, 11)}.", StringComparison.Ordinal);

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task ANarrowingOfAnotherKindOfRowNarrowsNothing()
    {
        var store = new SetStore().WithRoots(1);
        store.Gateway.Add("TestOp", Row(21, "TestRootRowId", 11, "op1a"), Row(22, "TestRootRowId", 11, "op1b"));
        var narrowing = new ChildNarrowing(typeof(TestMapConfiguration), "Name", ["nothing-by-this-name"]);

        var result = await store.Domain.Get("root1", Levels, narrowing, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue.ShouldBeOfType<TestRootConfiguration>().Operations.Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ASingleReadByIdGivesTheSameRowsAsTheListRead()
    {
        // One root: the fake domain read answers every domain row it holds whatever the id, so a second would make the single read ambiguous.
        var store = new SetStore().WithRoots(1);
        store.Gateway.Add("TestOp", Row(21, "TestRootRowId", 11, "op1a"), Row(22, "TestRootRowId", 11, "op1b"));
        store.Gateway.Add("TestMap", Row(31, "TestOpRowId", 21, "m1a"), Row(32, "TestOpRowId", 22, "m1b"));

        var listed = await store.Domain.Get(Levels, TestContext.Current.CancellationToken);
        var single = await store.Domain.Get(store.DomainIds[0], Levels, TestContext.Current.CancellationToken);

        listed.HasSucceeded(out var listedValue).ShouldBeTrue(listed.CurrentMessage);
        single.HasSucceeded(out var singleValue).ShouldBeTrue(single.CurrentMessage);
        var fromList = listedValue!.Cast<TestRootConfiguration>().Single(root => root.Id == store.DomainIds[0]);
        var alone = singleValue.ShouldBeOfType<TestRootConfiguration>();
        alone.Name.ShouldBe(fromList.Name);
        alone.Operations.Select(op => op.Name).ShouldBe(fromList.Operations.Select(op => op.Name));
        alone.Operations.SelectMany(op => op.Mappings).Select(map => map.Name).ShouldBe(fromList.Operations.SelectMany(op => op.Mappings).Select(map => map.Name));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task EveryChildGoesToTheRowItHangsFrom()
    {
        var store = new SetStore().WithRoots(3);
        store.Gateway.Add("TestOp", Row(21, "TestRootRowId", 11, "op1a"), Row(22, "TestRootRowId", 11, "op1b"), Row(23, "TestRootRowId", 12, "op2"));
        store.Gateway.Add("TestMap", Row(31, "TestOpRowId", 21, "m1a"), Row(32, "TestOpRowId", 23, "m2"));

        var result = await store.Domain.Get(Levels, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var roots = resultValue!.Cast<TestRootConfiguration>().ToDictionary(root => root.Name);
        roots["root1"].Operations.Select(op => op.Name).ShouldBe(["op1a", "op1b"]);
        roots["root2"].Operations.Select(op => op.Name).ShouldBe(["op2"]);
        roots["root3"].Operations.ShouldBeEmpty();
        roots["root1"].Operations.Single(op => op.Name == "op1a").Mappings.Select(map => map.Name).ShouldBe(["m1a"]);
        roots["root1"].Operations.Single(op => op.Name == "op1b").Mappings.ShouldBeEmpty();
        roots["root2"].Operations.Single().Mappings.Select(map => map.Name).ShouldBe(["m2"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARowKeepsItsIdentityFromTheDomainRow()
    {
        var store = new SetStore().WithRoots(2);

        var result = await store.Domain.Get(Levels, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Select(root => root.Id).OrderBy(id => id).ShouldBe(store.DomainIds.OrderBy(id => id));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Performance")]
    public async Task ASetLargerThanOneStatementCarriesIsReadInChunks()
    {
        var count = SmallKeyChunkSize + 1;
        var store = new SetStore(SmallKeyChunkSize).WithRoots(count);
        for (var i = 0; i < count; i++)
            store.Gateway.Add("TestOp", Row(1000 + i, "TestRootRowId", 11 + i, $"op{i}"));

        var result = await store.Domain.Get(Levels, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Count.ShouldBe(count);
        resultValue.Cast<TestRootConfiguration>().ShouldAllBe(root => root.Operations.Count == 1);
        store.Gateway.Reads("TestRoot").ShouldBe(2);
        store.Gateway.Reads("TestOp").ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Cascade")]
    public async Task NoLevelsReadsNoChildTable()
    {
        var store = new SetStore().WithRoots(2);
        store.Gateway.Add("TestOp", Row(21, "TestRootRowId", 11, "op1"));

        var result = await store.Domain.Get(ConfigurationLevels.RecordOnly, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Cast<TestRootConfiguration>().ShouldAllBe(root => root.Operations.Count == 0);
        store.Gateway.Reads("TestOp").ShouldBe(0);
        store.Gateway.Reads("TestMap").ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChildOfARowNotInTheSetFailsTheReadAndIsNotDropped()
    {
        var store = new SetStore().WithRoots(2);
        store.Gateway.Add("TestOp", Row(21, "TestRootRowId", 999, "stray"));
        store.Gateway.IgnoreFilters = true;

        var result = await store.Domain.Get(Levels, TestContext.Current.CancellationToken);

        // The stored rows contradict each other and the caller's request was right: an Internal failure, not a Validation one (FDW-10131).
        result.IsFailure.ShouldBeTrue();
        result.FailureResultCode().ShouldBe(91721);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Cascade")]
    public async Task ADomainRowWithNoCurrentImplementationIsLeftOutOfTheList()
    {
        var store = new SetStore().WithRoots(2);
        store.Gateway.Remove("TestRoot", 12);

        var result = await store.Domain.Get(Levels, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.Select(root => root.Name).ShouldBe(["root1"]);
    }

    private static Dictionary<string, object?> Row(int rowId, string ownerColumn, int ownerRowId, string name)
        => new(StringComparer.Ordinal) { ["RowId"] = rowId, [ownerColumn] = ownerRowId, ["Id"] = Guid.NewGuid(), ["Name"] = name };

    /// <summary>A domain provider over a store that holds roots, their operations and the operations' mappings, and counts what is read.</summary>
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFillingProviderIsHandedAListOnceWithTheIdentityAlreadyStamped()
    {
        // FDW-6208: a page of 580 data sets is one read of the descriptions, never 580, and the descriptions are keyed by the domain Id, which a record holds only
        // after it is composed.
        var store = new SetStore(filling: true).WithRoots(3);

        var listed = await store.Filling!.Get(Levels, TestContext.Current.CancellationToken);

        listed.IsSuccess.ShouldBeTrue(listed.CurrentMessage);
        store.Filling.Filled.ShouldHaveSingleItem().ShouldBe(store.DomainIds);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFillingProviderIsHandedThePageOnceAndASingleReadAListOfOne()
    {
        var store = new SetStore(filling: true).WithRoots(3);

        var page = await store.Filling!.Get(0, 10, Levels, TestContext.Current.CancellationToken);
        var members = new List<ITestRootImplementationConfiguration>();
        await foreach (var member in page.ShouldHaveSucceeded()!.Items) members.Add(member);
        var single = await store.Filling.Get("root1", Levels, TestContext.Current.CancellationToken);

        page.IsSuccess.ShouldBeTrue(page.CurrentMessage);
        single.HasSucceeded(out var singleValue).ShouldBeTrue(single.CurrentMessage);
        members.Count.ShouldBe(3);
        store.Filling.Filled.Count.ShouldBe(2);
        store.Filling.Filled[0].ShouldBe(store.DomainIds);
        store.Filling.Filled[1].ShouldBe([store.DomainIds[0]]);
        singleValue!.Id.ShouldBe(store.DomainIds[0]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Performance")]
    public async Task APageThatStatesItLeavesOutTheFillIsNotHandedToTheFillingProviderAndAPageThatStatesWholeIs()
    {
        // FDW-6124: a list page that does not show the text does not read it: the members come back as their own rows hold them, and the observer is not called.
        var store = new SetStore(filling: true).WithRoots(3);

        var lean = await store.Filling!.Get(0, 10, Levels, ConfigurationReadOptions.WithoutFilledMembers, TestContext.Current.CancellationToken);
        var leanMembers = new List<ITestRootImplementationConfiguration>();
        await foreach (var member in lean.ShouldHaveSucceeded()!.Items.WithCancellation(TestContext.Current.CancellationToken)) leanMembers.Add(member);
        var filledBefore = store.Filling.Filled.Count;

        var whole = await store.Filling.Get(0, 10, Levels, ConfigurationReadOptions.Whole, TestContext.Current.CancellationToken);
        var wholeMembers = new List<ITestRootImplementationConfiguration>();
        await foreach (var member in whole.ShouldHaveSucceeded()!.Items.WithCancellation(TestContext.Current.CancellationToken)) wholeMembers.Add(member);

        lean.IsSuccess.ShouldBeTrue(lean.CurrentMessage);
        leanMembers.Select(member => member.Id).ShouldBe(store.DomainIds);
        lean.ShouldHaveSucceeded()!.Outcome.IsSuccess.ShouldBeTrue();
        filledBefore.ShouldBe(0);
        wholeMembers.Count.ShouldBe(3);
        store.Filling.Filled.ShouldHaveSingleItem().ShouldBe(store.DomainIds);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFailingFillFailsTheReadAndAReadAsOfAPastInstantIsRefusedBeforeAnythingIsFilled()
    {
        var failing = new SetStore(filling: true, fillFails: true).WithRoots(1);
        var refused = new SetStore(filling: true).WithRoots(1);

        var read = await failing.Filling!.Get("root1", Levels, TestContext.Current.CancellationToken);
        var past = await refused.Filling!.Get(refused.DomainIds[0], DateTimeOffset.UtcNow.AddDays(-1), TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.CurrentMessage.ShouldNotBeNull().ShouldContain("fill refused");
        past.IsFailure.ShouldBeTrue();
        past.CurrentMessage.ShouldNotBeNull().ShouldContain("past instant");
        refused.Filling.Filled.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChildReadHandsTheChildFillTheMembersIdAndItsChildrenOnce()
    {
        // FDW-6777: the field list of a data set reads its fields as a child read, which reaches no FillSet; a child's description is owned by the member it hangs
        // from, so the fill is handed that member's Id with the children.
        var store = new SetStore(childFilling: true).WithRoots(2);
        store.Gateway.Add("TestOp", Row(21, "TestRootRowId", 11, "op1a"), Row(22, "TestRootRowId", 11, "op1b"), Row(23, "TestRootRowId", 12, "op2"));

        var read = await store.ChildFilling.Get<TestOpConfiguration>("root1", ConfigurationLevels.RecordOnly, TestContext.Current.CancellationToken);

        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        readValue!.Select(op => op.Name).ShouldBe(["op1a", "op1b"]);
        var filled = store.ChildFilling.Filled.ShouldHaveSingleItem();
        filled.MemberId.ShouldBe(store.DomainIds[0]);
        filled.Children.ShouldBe(["op1a", "op1b"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFailingChildFillFailsTheChildReadAndAReadOfNoChildrenIsNotFilled()
    {
        var failing = new SetStore(childFilling: true, fillFails: true).WithRoots(1);
        failing.Gateway.Add("TestOp", Row(21, "TestRootRowId", 11, "op1"));
        var empty = new SetStore(childFilling: true).WithRoots(1);

        var refused = await failing.ChildFilling.Get<TestOpConfiguration>("root1", ConfigurationLevels.RecordOnly, TestContext.Current.CancellationToken);
        var none = await empty.ChildFilling.Get<TestOpConfiguration>("root1", ConfigurationLevels.RecordOnly, TestContext.Current.CancellationToken);

        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("child fill refused");
        none.HasSucceeded(out var noneValue).ShouldBeTrue(none.CurrentMessage);
        noneValue.ShouldNotBeNull().ShouldBeEmpty();
        empty.ChildFilling.Filled.ShouldBeEmpty();
    }

    [Theory]
    [Trait("Priority", "P2")]
    [Trait("Category", "Performance")]
    [InlineData(true, 3)]
    [InlineData(false, 0)]
    public async Task EachComposedRowIsLoggedOnlyWhenTraceIsOn(bool trace, int lines)
    {
        var store = new SetStore().WithRoots(3);
        var logger = new Mock<ILogger<ImplementationProviderBase<TestRootConfiguration, ITestRootImplementationConfiguration>>>();
        logger.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(trace);
        var implementation = new TestRootImplementationProvider(new Gateways(store.Gateway, 1000), logger.Object);
        store.Domain.Register("Default", implementation);

        foreach (var id in store.DomainIds)
        {
            var read = await implementation.Get(id, TestContext.Current.CancellationToken);
            read.ShouldHaveSucceeded().ShouldNotBeNull();
        }

        logger.Verify(
            l => l.Log(
                LogLevel.Trace, It.Is<EventId>(e => e.Id == 11020), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Exactly(lines));
    }

    [Theory]
    [Trait("Priority", "P2")]
    [Trait("Category", "Performance")]
    [InlineData(true, 3)]
    [InlineData(false, 0)]
    public async Task EachRowOfAListIsLoggedOnlyWhenTraceIsOn(bool trace, int lines)
    {
        var logger = new Mock<ILogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>>();
        logger.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(trace);
        var store = new SetStore(domainLogger: logger.Object).WithRoots(3);

        var result = await store.Domain.Get(Levels, TestContext.Current.CancellationToken);

        result.ShouldHaveSucceeded().ShouldNotBeNull().Count.ShouldBe(3);
        logger.Verify(
            l => l.Log(
                LogLevel.Trace, It.Is<EventId>(e => e.Id == 11015), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Exactly(lines));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Cascade")]
    public async Task ThePlatformsOwnMemberIsReadWithoutTheMembersAnotherDomainFills()
    {
        // FDW-10803: a host reads the platform's own members before any description can be relied on; the fill refuses here, and the read does not ask it.
        var store = new SetStore(filling: true, fillFails: true);
        var id = Guid.NewGuid();
        store.Gateway.AddDomain(
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["RowId"] = 1, ["Id"] = id, ["Name"] = "root1", ["TenantId"] = PlatformTenants.DefaultTenant },
            new DomainConfiguration { Id = id, Name = "root1", Domain = "TestRoot", Implementation = "Default" });
        store.Gateway.Add("TestRoot", Row(11, "TestRootDomainRowId", 1, "root1"));

        var read = await store.Filling!.GetPlatformOwned("root1", TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.ShouldHaveSucceeded().ShouldNotBeNull();
        store.Filling.Filled.ShouldBeEmpty();
    }

    private sealed class SetStore
    {
        public SetStore(
            int keyChunkSize = 1000, bool filling = false, bool fillFails = false, bool childFilling = false,
            ILogger<DomainConfigurationProviderBase<ITestRootImplementationConfiguration>>? domainLogger = null)
        {
            Gateway = new CountingGateway();
            var gateways = new Gateways(Gateway, keyChunkSize);
            Domain = new TestRootDomainProvider(gateways, domainLogger);
            Domain.Register("Default", new TestRootImplementationProvider(gateways));
            ChildFilling = new TestChildFillingRootDomainProvider(gateways, childFilling && fillFails);
            ChildFilling.Register("Default", new TestRootImplementationProvider(gateways));
            if (!filling) return;

            Filling = new TestFillingRootDomainProvider(gateways, fillFails);
            Filling.Register("Default", new TestRootImplementationProvider(gateways));
        }

        /// <summary>Gets the same store read through a provider that declares it fills the children of a child read (FDW-6777).</summary>
        public TestChildFillingRootDomainProvider ChildFilling { get; }

        /// <summary>Gets the same store read through a provider that declares it fills members from another domain, when asked for.</summary>
        public TestFillingRootDomainProvider? Filling { get; }

        public CountingGateway Gateway { get; }

        public TestRootDomainProvider Domain { get; }

        public List<Guid> DomainIds { get; } = [];

        /// <summary>Holds <paramref name="count"/> roots, each with its domain row and implementation row and no children.</summary>
        public SetStore WithRoots(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var id = Guid.NewGuid();
                DomainIds.Add(id);
                var name = $"root{i + 1}";
                Gateway.AddDomain(
                    new Dictionary<string, object?>(StringComparer.Ordinal) { ["RowId"] = 1 + i, ["Id"] = id },
                    new DomainConfiguration { Id = id, Name = name, Domain = "TestRoot", Implementation = "Default" });
                Gateway.Add("TestRoot", new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["RowId"] = 11 + i, ["TestRootDomainRowId"] = 1 + i, ["Id"] = Guid.NewGuid(), ["Name"] = name,
                });
            }

            return this;
        }
    }

    private sealed class Gateways : IConfigurationGatewayProvider
    {
        private readonly IConfigurationGateway _gateway;

        public Gateways(IConfigurationGateway gateway, int keyChunkSize)
        {
            _gateway = gateway;
            KeyChunkSize = keyChunkSize;
        }

        public int KeyChunkSize { get; }

        public Result<IConfigurationGateway> Get(string connectionName) => Result<IConfigurationGateway>.Succeeded(_gateway);

        public Result Register(IConfigurationGateway gateway) => Result.Succeeded();
    }

    /// <summary>
    /// A gateway that holds rows by container, answers a read by the <c>IN</c> condition it carries (as a store does) and counts the statements that read each container.
    /// </summary>
    private sealed class CountingGateway : IConfigurationGateway
    {
        private readonly Dictionary<string, List<Dictionary<string, object?>>> _rows = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _reads = new(StringComparer.Ordinal);
        private readonly List<DomainConfiguration> _domainRecords = [];

        public CountingGateway() => DataStores = [Tree()];

        /// <summary>Answers every read with every row it holds, ignoring the condition: a store that returned rows it was not asked for.</summary>
        public bool IgnoreFilters { get; set; }

        public string ConnectionName => "PlatformConfiguration";

        public IReadOnlyList<IDataStore> DataStores { get; }

        /// <inheritdoc/>
        public Guid? SystemContextTenant => null;

        /// <inheritdoc/>
        public Guid? ActiveTenant => null;

        public int Reads(string container) => _reads.GetValueOrDefault(container);

        public void Add(string container, params Dictionary<string, object?>[] rows)
        {
            if (!_rows.TryGetValue(container, out var held))
                _rows[container] = held = [];

            held.AddRange(rows);
        }

        public void AddDomain(Dictionary<string, object?> row, DomainConfiguration record)
        {
            Add("TestRootDomain", row);
            _domainRecords.Add(record);
        }

        public void Remove(string container, int rowId)
            => _rows[container].RemoveAll(row => Equals(row["RowId"], rowId));

        public void InvalidateCachedResults(DataStoreTarget target)
        {
        }

        public Task<Result<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        {
            if (typeof(T) == typeof(IEnumerable<DomainConfiguration>))
                return Task.FromResult(Result<T>.Succeeded((T)(object)(IgnoreFilters ? _domainRecords.ToList() : SelectedDomainRecords(command))));

            if (typeof(T) == typeof(IEnumerable<Dictionary<string, object?>>))
            {
                _reads[target.Container] = _reads.GetValueOrDefault(target.Container) + 1;
                var held = _rows.GetValueOrDefault(target.Container) ?? [];
                var selected = IgnoreFilters ? held : held.Where(row => Selected(command, row)).ToList();
                return Task.FromResult(Result<T>.Succeeded((T)(object)selected.Select(row => new Dictionary<string, object?>(row, StringComparer.Ordinal)).ToList()));
            }

            if (typeof(T).IsGenericType && typeof(T).GetGenericTypeDefinition() == typeof(IEnumerable<>))
                return Task.FromResult(Result<T>.Succeeded((T)(object)Array.CreateInstance(typeof(T).GetGenericArguments()[0], 0)));

            return Task.FromResult(Result<T>.NoValue());
        }

        // A domain record is selected when it meets every Name and Id condition the command carries, as a store compares them: a read by name or by id answers that member and
        // not every member held. Any other condition (the version flags) is not asked, because only current rows are held.
        private List<DomainConfiguration> SelectedDomainRecords(IDataCommand command)
        {
            if (command is not IQueryCommand { Filter.Root: { } root })
                return _domainRecords.ToList();

            var asked = Conditions(root).Where(c => c.PropertyName is nameof(DomainConfiguration.Name) or nameof(DomainConfiguration.Id)).ToList();
            return _domainRecords.Where(record => asked.All(c => Meets(c, record))).ToList();
        }

        private static bool Meets(FilterCondition condition, DomainConfiguration record)
        {
            var held = Text(condition.PropertyName == nameof(DomainConfiguration.Id) ? record.Id : record.Name);
            return condition.Value is IEnumerable and not string
                ? ((IEnumerable)condition.Value).Cast<object?>().Any(wanted => string.Equals(Text(wanted), held, StringComparison.OrdinalIgnoreCase))
                : string.Equals(Text(condition.Value), held, StringComparison.OrdinalIgnoreCase);
        }

        // A row is selected when every IN condition names a column it holds the value of, as a store compares them.
        private static bool Selected(IDataCommand command, Dictionary<string, object?> row)
        {
            if (command is not IQueryCommand { Filter.Root: { } root })
                return true;

            return Conditions(root)
                .Where(c => string.Equals(c.Operator.SqlOperator, "IN", StringComparison.Ordinal) && c.Value is IEnumerable and not string)
                .All(c => row.TryGetValue(c.PropertyName, out var value)
                          && ((IEnumerable)c.Value!).Cast<object?>().Any(wanted => string.Equals(Text(wanted), Text(value), StringComparison.Ordinal)));
        }

        private static string Text(object? value) => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;

        private static IEnumerable<FilterCondition> Conditions(IFilterNode node)
        {
            if (node is FilterCondition condition)
            {
                yield return condition;
                yield break;
            }

            if (node is FilterGroup group)
            {
                foreach (var nested in group.Nodes.SelectMany(Conditions))
                    yield return nested;
            }
        }

        public Task<Result<T>> Execute<T>(IDataCommand command, CancellationToken cancellationToken = default)
            => Execute<T>(command, default(DataStoreTarget)!, cancellationToken);

        public Task<Result<T>> Execute<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken = default)
            => Execute<T>(command, target, cancellationToken);

        public Task<Result> Execute(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
            => Task.FromResult<Result>(Result.Succeeded());

        // A child read (FDW-6777): the rows of the read container that hang, down the ownership chain, from the row its owner condition names
        // ("<container>.<column> = value", the domain row by its Id), each mapped to the row type as a store maps it. The set read never takes this path.
        public Task<Result<IEnumerable<object>>> Execute(IDataCommand command, DataStoreTarget target, Type rowType, CancellationToken cancellationToken = default)
        {
            _reads[target.Container] = _reads.GetValueOrDefault(target.Container) + 1;
            var owner = command is IQueryCommand { Filter.Root: { } root }
                ? Conditions(root).FirstOrDefault(c => string.Equals(c.Operator.SqlOperator, "=", StringComparison.Ordinal) && c.PropertyName.Contains('.', StringComparison.Ordinal)
                                                       && !c.PropertyName.EndsWith(".IsCurrent", StringComparison.Ordinal) && !c.PropertyName.EndsWith(".IsDeleted", StringComparison.Ordinal))
                : null;
            if (owner is null)
                return Task.FromResult<Result<IEnumerable<object>>>(Failure.From(new GenericMessage("A child read names its owner with one condition on <container>.<column>")));

            var dot = owner.PropertyName.IndexOf('.', StringComparison.Ordinal);
            var level = Array.IndexOf(Chain, owner.PropertyName[..dot]);
            if (level < 0)
                return Task.FromResult<Result<IEnumerable<object>>>(Failure.From(new GenericMessage($"{owner.PropertyName} is not a container of the fixture's tree")));

            var column = owner.PropertyName[(dot + 1)..];
            var rowIds = (_rows.GetValueOrDefault(Chain[level]) ?? [])
                .Where(row => row.TryGetValue(column, out var value) && string.Equals(Text(value), Text(owner.Value), StringComparison.Ordinal))
                .Select(row => Text(row["RowId"]))
                .ToHashSet(StringComparer.Ordinal);
            List<Dictionary<string, object?>> rows = [];
            for (var below = level + 1; below < Chain.Length; below++)
            {
                var foreignKey = string.Concat(Chain[below - 1], "RowId");
                rows = [.. (_rows.GetValueOrDefault(Chain[below]) ?? []).Where(row => row.TryGetValue(foreignKey, out var value) && rowIds.Contains(Text(value)))];
                if (string.Equals(Chain[below], target.Container, StringComparison.Ordinal)) break;
                rowIds = rows.Select(row => Text(row["RowId"])).ToHashSet(StringComparer.Ordinal);
            }

            var mapper = PocoMapperCollection.ByName(rowType.Name);
            List<object> mapped = [];
            foreach (var row in rows)
            {
                var item = mapper.MapFromDictionary(new Dictionary<string, object?>(row, StringComparer.Ordinal), NullLogger.Instance);
                if (!item.HasSucceeded(out var itemValue) || itemValue is not { } value)
                    return Task.FromResult<Result<IEnumerable<object>>>(Failure.From(new GenericMessage($"The fixture could not map a {target.Container} row to {rowType.Name}")));
                mapped.Add(value);
            }

            return Task.FromResult(Result<IEnumerable<object>>.Succeeded(mapped));
        }

        // The ownership chain of Tree(), from the domain row down: each container's Foreign key to the one above it is "<the one above>RowId".
        private static readonly string[] Chain = ["TestRootDomain", "TestRoot", "TestOp", "TestMap"];

        public Task<Result<T>> Execute<T>(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
            => Task.FromResult<Result<T>>(Failure.From(new GenericMessage("DataSet routing not supported in CountingGateway")));

        public Task<Result<Fdw.Data.RowSources.Abstractions.IRecordSource<Fdw.Data.RowSources.Abstractions.DataRecord>>> OpenRecordSource(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();


        public Task<Result<Fdw.Data.RowSources.Abstractions.IRecordSource<Fdw.Data.RowSources.Abstractions.DataRecord>>> OpenRecordSource(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<Result<IDataGatewayTransaction>> BeginTransaction(string connectionName, CancellationToken cancellationToken = default)
            => throw new NotImplementedException();

        public Task<Result<T>> Execute<T>(IVectorizedDataCommand<T> command, DataStoreTarget target, CancellationToken cancellationToken = default)
            => Task.FromResult<Result<T>>(Failure.From(new GenericMessage("Vectorized commands not supported in CountingGateway")));

        string IPlatformService.Id => "CountingGateway";

        string IPlatformService.ServiceType => "DataGateway";

        bool IPlatformService.IsAvailable => true;

        Task<Result<T>> IGenericService.Execute<T>(IGenericCommand command, CancellationToken cancellationToken)
            => throw new NotSupportedException("This fixture routes by target, never by a bare command.");

        Task<Result> IGenericService.Execute(IGenericCommand command, CancellationToken cancellationToken)
            => throw new NotSupportedException("This fixture routes by target, never by a bare command.");

        // The ownership tree: a domain row owns its implementation row, which owns operations, which own mappings. Each owner is referenced by the owned
        // container's Foreign key to its Physical key (RowId).
        private static IDataStore Tree()
        {
            var containers = new List<IDataContainer>();
            var path = new Mock<IDataNodePath>();
            path.Setup(p => p.Name).Returns("pipe");
            path.Setup(p => p.Containers).Returns(containers);
            path.Setup(p => p.Container(It.IsAny<string>())).Returns((string name) =>
                containers.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal)) is { } found
                    ? Result<IDataContainer>.Succeeded(found)
                    : Failure.From(new GenericMessage($"No container '{name}'")));

            IDataContainer Container(string name, params (string Column, IDataContainer Owned)[] owns)
            {
                var container = new Mock<IDataContainer>();
                container.Setup(c => c.Name).Returns(name);
                container.Setup(c => c.Parent).Returns(path.Object);
                container.Setup(c => c.Keys).Returns([Key("Physical", "RowId"), Key("Logical", "Id")]);
                IReadOnlyList<ReferencingKeyBinding> referencing = [.. owns.Select(o => new ReferencingKeyBinding(Key("Foreign", o.Column, Referenced()), o.Owned))];
                container.Setup(c => c.ReferencingKeys).Returns(Result<IReadOnlyList<ReferencingKeyBinding>>.Succeeded(referencing));
                containers.Add(container.Object);
                return container.Object;
            }

            var map = Container("TestMap");
            var op = Container("TestOp", ("TestOpRowId", map));
            var root = Container("TestRoot", ("TestRootRowId", op));
            Container("TestRootDomain", ("TestRootDomainRowId", root));

            var store = new Mock<IDataStore>();
            store.Setup(s => s.Name).Returns("PlatformConfiguration");
            store.Setup(s => s.Paths).Returns([path.Object]);
            store.Setup(s => s.Path(It.IsAny<string>())).Returns(Result<IDataNodePath>.Succeeded(path.Object));
            return store.Object;
        }

        private static IDataField Referenced()
        {
            var field = new Mock<IDataField>();
            field.Setup(f => f.Name).Returns("RowId");
            return field.Object;
        }

        private static IContainerKey Key(string keyType, string column, IDataField? referenced = null)
        {
            var local = new Mock<IDataField>();
            local.Setup(f => f.Name).Returns(column);
            var keyField = new Mock<IContainerKeyField>();
            keyField.Setup(k => k.LocalField).Returns(local.Object);
            keyField.Setup(k => k.ReferencedField).Returns(referenced);
            KeyTypeBase type = keyType switch
            {
                "Physical" => new PhysicalKeyType(),
                "Logical" => new LogicalKeyType(),
                "Foreign" => new ForeignKeyType(),
                _ => throw new ArgumentOutOfRangeException(nameof(keyType), keyType, "unsupported key type in test"),
            };
            var key = new Mock<IContainerKey>();
            key.Setup(k => k.KeyType).Returns(type);
            key.Setup(k => k.KeyName).Returns($"{keyType}_{column}");
            key.Setup(k => k.KeyFields).Returns([keyField.Object]);
            return key.Object;
        }
    }
}
