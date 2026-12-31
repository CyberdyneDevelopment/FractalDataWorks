using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.TestDouble;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// A configuration read that finds nothing is kept as any other read is, and a write to the table it read drops it, so a row written
/// later is seen at once. The caller whose session context keeps no empty answer (the deny principal) reads again every time. A value
/// derived from reads that found nothing is kept until a write to one of those tables.
/// </summary>
[Trait("Category", "Caching")]
public sealed class ConfigurationGatewayEmptyReadTests
{
    private const string Connection = "PlatformConfiguration";
    private static readonly DataStoreTarget TenantSettings = new(Connection, "settings", "TenantSetting");

    private const string MockKind = "mock";
    private const string NoEmptyAnswerKind = "noEmptyAnswer";

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadThatFindsNothingIsAnsweredFromTheCacheTheSecondTime()
    {
        var store = new CountingStore();
        var gateway = store.Gateway(MockConnectionType.OptionName, caller: null);

        (await Read(gateway)).ShouldBeEmpty();
        (await Read(gateway)).ShouldBeEmpty();

        store.Reads.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AWriteToTheTableMakesTheNextReadGoToTheStoreAndSeeTheRow()
    {
        var store = new CountingStore();
        var gateway = store.Gateway(MockConnectionType.OptionName, caller: null);
        (await Read(gateway)).ShouldBeEmpty();

        var written = await gateway.Execute(new InsertCommand<object>(new object()), TenantSettings, TestContext.Current.CancellationToken);
        written.IsSuccess.ShouldBeTrue(written.CurrentMessage);

        (await Read(gateway)).ShouldHaveSingleItem();
        store.Reads.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnEmptyReadOfACallerWhoseSessionKeepsNoEmptyAnswerIsReadAgain()
    {
        var store = new CountingStore();
        var gateway = store.Gateway(ProbeUnknownCallerConnectionType.OptionName, caller: null);

        (await Read(gateway)).ShouldBeEmpty();
        (await Read(gateway)).ShouldBeEmpty();

        store.Reads.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AnEmptyReadOfASignedInCallerOfThatSameKindIsKept()
    {
        var store = new CountingStore();
        var gateway = store.Gateway(ProbeUnknownCallerConnectionType.OptionName, SignedIn());

        (await Read(gateway)).ShouldBeEmpty();
        (await Read(gateway)).ShouldBeEmpty();

        store.Reads.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ARowThatIsFoundIsKeptForACallerWhoseSessionKeepsNoEmptyAnswer()
    {
        var store = new CountingStore();
        store.Rows.Add(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Name"] = "held" });
        var gateway = store.Gateway(ProbeUnknownCallerConnectionType.OptionName, caller: null);

        (await Read(gateway)).ShouldHaveSingleItem();
        (await Read(gateway)).ShouldHaveSingleItem();

        store.Reads.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AValueBuiltFromAReadThatFoundNothingIsKeptUntilTheTableIsWritten()
    {
        var store = new CountingStore();
        var gateway = store.Gateway(MockConnectionType.OptionName, caller: null);
        var builds = 0;

        async Task<Result<string>> Build()
        {
            builds++;
            var rows = await Read(gateway);
            return Result<string>.Succeeded(string.Concat("rows:", rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        (await gateway.Derive("store", Build, _ => true, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldBe("rows:0");
        (await gateway.Derive("store", Build, _ => true, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldBe("rows:0");
        builds.ShouldBe(1);

        await gateway.Execute(new InsertCommand<object>(new object()), TenantSettings, TestContext.Current.CancellationToken);

        (await gateway.Derive("store", Build, _ => true, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldBe("rows:1");
        builds.ShouldBe(2);
        store.Reads.ShouldBe(2);
    }

    // FDW-11244: another host's write reaches this gateway's cache late, so a read that must see it goes to the store.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnUncachedReadSeesARowAnotherHostWroteAndKeepsNothing()
    {
        var store = new CountingStore();
        var gateway = store.Gateway(MockConnectionType.OptionName, caller: null);
        (await Read(gateway)).ShouldBeEmpty();
        store.Rows.Add(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Name"] = "written elsewhere" });

        using (UncachedConfigurationReads.Begin())
        {
            (await Read(gateway)).ShouldHaveSingleItem();
            (await gateway.Execute(
                new QueryCommand<Dictionary<string, object?>>(), TenantSettings, typeof(Dictionary<string, object?>), TestContext.Current.CancellationToken))
                .ShouldHaveSucceeded().ShouldHaveSingleItem();
        }

        store.Reads.ShouldBe(3);
        (await Read(gateway)).ShouldBeEmpty();
        store.Reads.ShouldBe(3);
    }

    // ask feefdc1b: a build passes through no connection, so the gateway itself answers its list None as an empty list, cache on or off.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task AListBuiltFromNothingIsAnEmptyListAndASingleValueKeepsItsNone(bool cached)
    {
        var gateway = new CountingStore().Gateway(MockConnectionType.OptionName, caller: null, enableCache: cached);

        var list = await gateway.Derive(
            "list", () => Task.FromResult(Result<IReadOnlyList<string>>.NoValue()), _ => true, TestContext.Current.CancellationToken);
        list.IsSuccess.ShouldBeTrue(list.CurrentMessage);
        list.ShouldHaveSucceeded().ShouldBeEmpty();

        (await gateway.Derive(
            "single", () => Task.FromResult(Result<string>.NoValue()), _ => true, TestContext.Current.CancellationToken)).IsNone.ShouldBeTrue();
    }

    [Theory]
    [InlineData(MockKind, true, 1)]
    [InlineData(MockKind, false, 2)]
    [InlineData(NoEmptyAnswerKind, true, 2)]
    [Trait("Priority", "P0")]
    public async Task AnEmptyListBuiltFromReadsIsKeptAsAnEmptyReadIs(string kind, bool keeps, int expected)
    {
        var store = new CountingStore();
        var gateway = store.Gateway(
            string.Equals(kind, MockKind, StringComparison.Ordinal) ? MockConnectionType.OptionName : ProbeUnknownCallerConnectionType.OptionName,
            caller: null,
            keepsEmptyReads: keeps);
        var builds = 0;

        async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> Build()
        {
            builds++;
            return Result<IReadOnlyList<Dictionary<string, object?>>>.Succeeded(await Read(gateway));
        }

        (await gateway.Derive("members", Build, _ => true, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldBeEmpty();
        (await gateway.Derive("members", Build, _ => true, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldBeEmpty();

        builds.ShouldBe(expected);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AListThatHoldsSomethingIsKeptWhenTheHostKeepsNoEmptyRead()
    {
        var store = new CountingStore();
        store.Rows.Add(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Name"] = "held" });
        var gateway = store.Gateway(MockConnectionType.OptionName, caller: null, keepsEmptyReads: false);
        var builds = 0;

        async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> Build()
        {
            builds++;
            return Result<IReadOnlyList<Dictionary<string, object?>>>.Succeeded(await Read(gateway));
        }

        (await gateway.Derive("members", Build, _ => true, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldHaveSingleItem();
        (await gateway.Derive("members", Build, _ => true, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldHaveSingleItem();

        builds.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AnEmptyListItsBuilderRefusesIsNotKeptEitherWay()
    {
        var store = new CountingStore();
        var gateway = store.Gateway(MockConnectionType.OptionName, caller: null);
        var builds = 0;

        async Task<Result<IReadOnlyList<Dictionary<string, object?>>>> Build()
        {
            builds++;
            return Result<IReadOnlyList<Dictionary<string, object?>>>.Succeeded(await Read(gateway));
        }

        (await gateway.Derive("members", Build, _ => false, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldBeEmpty();
        (await gateway.Derive("members", Build, _ => false, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldBeEmpty();

        builds.ShouldBe(2);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    [Trait("Priority", "P0")]
    public async Task TheHostSettingSaysWhetherAnEmptyReadIsKept(bool keeps, int reads)
    {
        var store = new CountingStore();
        var gateway = store.Gateway(MockConnectionType.OptionName, caller: null, keepsEmptyReads: keeps);

        (await Read(gateway)).ShouldBeEmpty();
        (await Read(gateway)).ShouldBeEmpty();

        store.Reads.ShouldBe(reads);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ARowThatIsFoundIsKeptWhenTheHostKeepsNoEmptyRead()
    {
        var store = new CountingStore();
        store.Rows.Add(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Name"] = "held" });
        var gateway = store.Gateway(MockConnectionType.OptionName, caller: null, keepsEmptyReads: false);

        (await Read(gateway)).ShouldHaveSingleItem();
        (await Read(gateway)).ShouldHaveSingleItem();

        store.Reads.ShouldBe(1);
    }

    [Theory]
    [InlineData(MockKind, true, 1)]
    [InlineData(MockKind, false, 2)]
    [InlineData(NoEmptyAnswerKind, true, 2)]
    [Trait("Priority", "P0")]
    public async Task AnEmptyReadOfTypedRowsIsKeptAsAnyOtherReadIs(string kind, bool keeps, int reads)
    {
        var store = new CountingStore();
        var gateway = store.Gateway(
            string.Equals(kind, MockKind, StringComparison.Ordinal) ? MockConnectionType.OptionName : ProbeUnknownCallerConnectionType.OptionName,
            caller: null,
            keepsEmptyReads: keeps);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var read = await gateway.Execute(
                new QueryCommand<Dictionary<string, object?>>(), TenantSettings, typeof(Dictionary<string, object?>), TestContext.Current.CancellationToken);
            read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
            read.ShouldHaveSucceeded().ShouldBeEmpty();
        }

        store.Reads.ShouldBe(reads);
    }

    // FDW-10131: the three reasons that shared DATA-71002 (502) each answer their own number.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task ATargetWithoutADataStoreIsAFaultOfTheCodeThatBuiltIt()
    {
        var gateway = new CountingStore().Gateway(MockConnectionType.OptionName, caller: null);
        var target = new DataStoreTarget(string.Empty, "settings", "TenantSetting");

        var written = await gateway.Execute(new InsertCommand<object>(new object()), target, TestContext.Current.CancellationToken);
        var read = await gateway.Execute<IEnumerable<Dictionary<string, object?>>>(
            new QueryCommand<Dictionary<string, object?>>(), target, TestContext.Current.CancellationToken);

        written.FailureResultCode().ShouldBe(91995);
        read.FailureResultCode().ShouldBe(91995);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ATargetWhoseDataStoreIsNotInTheSchemaKeepsTheNumberOfThatMiss()
    {
        var target = new DataStoreTarget("Elsewhere", "settings", "TenantSetting");

        var written = await new CountingStore().Gateway(MockConnectionType.OptionName, caller: null)
            .Execute(new InsertCommand<object>(new object()), target, TestContext.Current.CancellationToken);

        written.FailureResultCode().ShouldBe(31575);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AReadThatJoinsAContainerTheSchemaDoesNotDeclareIsAConfigurationFailure()
    {
        var query = new QueryCommand<Dictionary<string, object?>>
        {
            Joins = [new JoinExpression { TargetContainerName = "Undeclared", JoinType = "Inner", JoinConditions = [("Id", "TenantSettingId")] }],
        };

        var read = await new CountingStore().Gateway(MockConnectionType.OptionName, caller: null)
            .Execute(query, TenantSettings, typeof(Dictionary<string, object?>), TestContext.Current.CancellationToken);

        read.FailureResultCode().ShouldBe(61963);
        read.CurrentMessage.ShouldNotBeNull().ShouldContain("Undeclared");
    }

    private static async Task<List<Dictionary<string, object?>>> Read(ConfigurationGateway gateway)
    {
        var query = new QueryCommand<Dictionary<string, object?>>
        {
            Filter = new FilterExpression
            {
                Root = new FilterCondition { PropertyName = "Name", Operator = FilterOperators.ByName("Equal"), Value = "tenant/Documents.PreviewMaxRows" },
            },
        };

        var read = await gateway.Execute<IEnumerable<Dictionary<string, object?>>>(query, TenantSettings, TestContext.Current.CancellationToken);
        return [.. read.ShouldHaveSucceeded()];
    }

    private static IAuthenticationContext SignedIn()
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.IsAuthenticated).Returns(true);
        caller.SetupGet(c => c.UserId).Returns(Guid.NewGuid().ToString());
        return caller.Object;
    }

    // The configuration store: one table, the reads it answers counted, and a write that adds a row to it.
    private sealed class CountingStore : IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>
    {
        private readonly Mock<IDataConnection> _connection = new();

        public CountingStore()
        {
            _connection
                .Setup(c => c.Execute(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<Type>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    Reads++;
                    return Result<IEnumerable<object>>.Succeeded(Rows.ToList<object>());
                });
            _connection
                .Setup(c => c.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    Reads++;
                    return Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(Rows.ToList());
                });
            _connection
                .Setup(c => c.Execute(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    Rows.Add(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Name"] = "written" });
                    return Result.Succeeded();
                });
        }

        public List<Dictionary<string, object?>> Rows { get; } = [];

        public int Reads { get; private set; }

        public ConfigurationGateway Gateway(string connectionKind, IAuthenticationContext? caller, bool keepsEmptyReads = true, bool enableCache = true)
        {
            var accessor = new Mock<IAuthenticationContextAccessor>();
            accessor.SetupGet(a => a.Current).Returns(caller);

            var schema = new ConfigurationSchema
            {
                Connections = [new MockConnectionConfiguration { Name = Connection, Implementation = connectionKind }],
            };

            return new ConfigurationGateway(
                Connection,
                this,
                schema,
                NullLogger<ConfigurationGateway>.Instance,
                new DataGatewayResultCache(new MemoryCache(new MemoryCacheOptions()), loggerFactory: null),
                new MainDataGatewayConfiguration { IsEnabled = true, EnableCache = enableCache },
                accessor.Object,
                publisher: null,
                () => keepsEmptyReads,
                builtTree: [Tree()]);
        }

        public Task<Result<IGenericConnection>> Create(IConnectionImplementationConfiguration configuration, CancellationToken cancellationToken = default)
            => Task.FromResult<Result<IGenericConnection>>(Result<IGenericConnection>.Succeeded(_connection.Object));

        public Task<Result<Fdw.Abstractions.IGenericService>> Create(IImplementationConfiguration configuration, CancellationToken cancellationToken = default)
            => Task.FromResult<Result<Fdw.Abstractions.IGenericService>>(Result<Fdw.Abstractions.IGenericService>.Succeeded(_connection.Object));

        // The store as the schema declares it: the one path and the one table the reads and the write address.
        private static IDataStore Tree()
        {
            var container = new Mock<IDataContainer>();
            var path = new Mock<IDataNodePath>();
            var store = new Mock<IDataStore>();

            container.SetupGet(c => c.Name).Returns(TenantSettings.Container);
            container.SetupGet(c => c.Parent).Returns(path.Object);
            path.SetupGet(p => p.Name).Returns(TenantSettings.Path!);
            path.SetupGet(p => p.Containers).Returns([container.Object]);
            path.Setup(p => p.Container(TenantSettings.Container)).Returns(Result<IDataContainer>.Succeeded(container.Object));
            store.SetupGet(s => s.Name).Returns(Connection);
            store.SetupGet(s => s.Paths).Returns([path.Object]);
            store.Setup(s => s.Path(TenantSettings.Path!)).Returns(Result<IDataNodePath>.Succeeded(path.Object));
            return store.Object;
        }
    }
}
