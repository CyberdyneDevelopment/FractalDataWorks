using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions.Logging;
using Fdw.Services.Data.Abstractions;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of ExecutionTenants.feature: the real <see cref="ExecutionTrackingService"/> over a mocked gateway, acting for a caller of a stated tenant
/// (FDW-1073, FDW-8038). Each step keeps exactly what the xUnit cases it replaces checked (FDW-9523).
/// </summary>
[Binding]
internal sealed class ExecutionTenantSteps
{
    private static readonly Dictionary<string, Guid> Tenants = new(StringComparer.Ordinal)
    {
        ["tenant A"] = Guid.Parse("0a000000-0000-0000-0000-00000000000a"),
        ["tenant B"] = Guid.Parse("0b000000-0000-0000-0000-00000000000b"),
    };

    private readonly Mock<IDataGateway> _gateway = new();
    private readonly List<IDataCommand> _writes = [];
    private readonly List<IDataCommand> _itemQueries = [];
    private IGenericMessage? _cancel;
    private ExecutionItem? _held;
    private Guid _rootRun;
    private Result? _answer;
    private Result<IPagedResponse<IExecutionItem>>? _listed;
    private Result<IReadOnlyList<IExecutionEvent>>? _events;

    private sealed class StubGatewayProvider(IDataGateway gateway) : IDataGatewayProvider
    {
        public IDataGateway ByName(string name) => gateway;
    }

    [Given("the store holds no execution items")]
    public void TheStoreHoldsNoItems() => Holds();

    [Given(@"^the store holds a running item of (tenant [AB])$")]
    public void TheStoreHoldsARunningItemOf(string tenant)
    {
        var id = Guid.NewGuid();
        _held = new ExecutionItem { Id = id, RootExecutionItemId = id, ItemType = "Job", Name = "Run", State = "Running", TenantId = Tenants[tenant] };
        Holds(_held);
    }

    [Given("the store's item read fails with {string}")]
    public void TheItemReadFailsWith(string text)
        => ItemReadAnswers(Failure.From(new GenericMessage(text)));

    [Given("the store's item read is cancelled")]
    public void TheItemReadIsCancelled()
    {
        // The gateway's own cancel (DataGatewayService): a Cancelled carrying its message, never a failure, which 2.0 refuses for a code under 20000 (FDW-6067).
        _cancel = ConnectionLimitLog<ExecutionTenantSteps>.OperationCancelled(NullLogger<ExecutionTenantSteps>.Instance, Guid.Empty);
        ItemReadAnswers(Cancelled.From(_cancel));
    }

    [When(@"^(.+) reads an item that is not there$")]
    public async Task ReadsAnItemThatIsNotThere(string caller)
        => _answer = (await Tracker(caller).GetItem(Guid.NewGuid(), TestContext.Current.CancellationToken)).WithoutValue();

    [When(@"^(.+) reads that item$")]
    public async Task ReadsThatItem(string caller)
        => _answer = (await Tracker(caller).GetItem(_held!.Id, TestContext.Current.CancellationToken)).WithoutValue();

    [When(@"^(.+) creates a root item that states no tenant$")]
    public async Task CreatesARootItemThatStatesNoTenant(string caller)
        => _answer = (await Tracker(caller).CreateItem(
            ExecutionItemTypes.Job, "Run", tenantId: null, subjectId: Guid.CreateVersion7(), dueAt: null, cancellationToken: TestContext.Current.CancellationToken)).WithoutValue();

    [When(@"^(.+) creates a root item for (tenant [AB])$")]
    public async Task CreatesARootItemFor(string caller, string tenant)
        => _answer = (await Tracker(caller).CreateItem(
            ExecutionItemTypes.Job, "Run", Tenants[tenant], subjectId: Guid.CreateVersion7(), dueAt: null, cancellationToken: TestContext.Current.CancellationToken)).WithoutValue();

    [When(@"^(.+) creates a child of that item that states no tenant$")]
    public async Task CreatesAChildThatStatesNoTenant(string caller)
        => _answer = (await Tracker(caller).CreateItem(
            ExecutionItemTypes.ByName("Task"), "Step", tenantId: null, subjectId: null, dueAt: null, parentId: _held!.Id,
            cancellationToken: TestContext.Current.CancellationToken)).WithoutValue();

    [When(@"^(.+) creates a child of that item for (tenant [AB])$")]
    public async Task CreatesAChildFor(string caller, string tenant)
        => _answer = (await Tracker(caller).CreateItem(
            ExecutionItemTypes.ByName("Task"), "Step", Tenants[tenant], subjectId: null, dueAt: null, parentId: _held!.Id,
            cancellationToken: TestContext.Current.CancellationToken)).WithoutValue();

    [When(@"^(.+) moves that item to ""(.+)""$")]
    public async Task MovesThatItemTo(string caller, string state)
        => _answer = await Tracker(caller).TransitionState(_held!.Id, ExecutionStateTypes.ByName(state), cancellationToken: TestContext.Current.CancellationToken);

    [When(@"^(.+) lists executions$")]
    public async Task ListsExecutions(string caller)
        => _answer = (_listed = await Tracker(caller).ListExecutions(cancellationToken: TestContext.Current.CancellationToken))?.WithoutValue();

    [When(@"^(.+) lists the executions of one root run$")]
    public async Task ListsTheExecutionsOfOneRootRun(string caller)
    {
        _rootRun = Guid.NewGuid();
        _answer = (_listed = await Tracker(caller).ListExecutions(rootId: _rootRun, cancellationToken: TestContext.Current.CancellationToken))?.WithoutValue();
    }

    [When(@"^(.+) reads the events of that item$")]
    public async Task ReadsTheEventsOfThatItem(string caller)
        => _answer = (_events = await Tracker(caller).GetEvents(_held!.Id, TestContext.Current.CancellationToken))?.WithoutValue();

    [Then("the answer is a failure")]
    public void TheAnswerIsAFailure() => Assert.True(Assert.IsAssignableFrom<Result>(_answer).IsFailure);

    [Then("the answer is a success")]
    public void TheAnswerIsASuccess() => Assert.True(Assert.IsAssignableFrom<Result>(_answer).IsSuccess);

    [Then("the answer is a failure that says the item is missing, with the single code {string}")]
    public void TheAnswerSaysMissing(string code)
    {
        Assert.True(Assert.IsAssignableFrom<Result>(_answer).IsFailure);
        Assert.True(FailureCategory.IsMissing(Assert.IsAssignableFrom<Result>(_answer)));
        Assert.Equal(code, Assert.Single(Assert.IsAssignableFrom<Result>(_answer).Messages).Code);
    }

    [Then("the answer is a failure that does not say the item is missing, with the single message {string}")]
    public void TheAnswerDoesNotSayMissing(string text)
    {
        Assert.True(Assert.IsAssignableFrom<Result>(_answer).IsFailure);
        Assert.False(FailureCategory.IsMissing(Assert.IsAssignableFrom<Result>(_answer)));
        Assert.Equal(text, Assert.Single(Assert.IsAssignableFrom<Result>(_answer).Messages).Message);
    }

    [Then("the answer carries the gateway's cancel code alone")]
    public void TheAnswerCarriesTheCancel() => Assert.Equal(_cancel!.Code, Assert.Single(Assert.IsAssignableFrom<Result>(_answer).Messages).Code);

    [Then("no item was written")]
    public void NoItemWasWritten() => Assert.Null(InsertedItem());

    [Then("nothing was written")]
    public void NothingWasWritten() => Assert.Empty(_writes);

    [Then(@"^the item written belongs to (tenant [AB])$")]
    public void TheItemWrittenBelongsTo(string tenant) => Assert.Equal(Tenants[tenant], InsertedItem()!.TenantId);

    [Then(@"^the list's filter holds ""(.+)"" equal to (tenant [AB])$")]
    public void TheFilterHoldsTenant(string property, string tenant) => AssertFilterHolds(property, Tenants[tenant]);

    [Then(@"^the list's filter holds ""(.+)"" equal to that run$")]
    public void TheFilterHoldsTheRun(string property) => AssertFilterHolds(property, _rootRun);

    [Then("the list's filter holds no {string} term")]
    public void TheFilterHoldsNoTerm(string property)
        => Assert.DoesNotContain(Conditions(Filter()?.Root), c => string.Equals(c.PropertyName, property, StringComparison.Ordinal));

    [Then("the answer is a success with no items")]
    public void TheAnswerIsASuccessWithNoItems()
    {
        Assert.True(Assert.IsAssignableFrom<Result<IPagedResponse<IExecutionItem>>>(_listed).IsSuccess);
        Assert.Empty(Assert.IsAssignableFrom<Result<IPagedResponse<IExecutionItem>>>(_listed).ShouldHaveSucceeded().Items);
    }

    [Then("the store was not queried for items")]
    public void TheStoreWasNotQueried() => Assert.Empty(_itemQueries);

    [Then("the answer is a success with no events")]
    public void TheAnswerIsASuccessWithNoEvents()
    {
        Assert.True(Assert.IsAssignableFrom<Result<IReadOnlyList<IExecutionEvent>>>(_events).IsSuccess);
        Assert.Empty(Assert.IsAssignableFrom<Result<IReadOnlyList<IExecutionEvent>>>(_events).ShouldHaveSucceeded());
    }

    private void Holds(params ExecutionItem[] items)
    {
        ItemReadAnswers(Result<IEnumerable<ExecutionItem>>.Succeeded(items));
        _gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((c, _, _) => _writes.Add(c))
            .ReturnsAsync(Result<int>.Succeeded(1));
        _gateway.WritesThroughUnits();
        _gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionEvent>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<ExecutionEvent>>.Succeeded(Array.Empty<ExecutionEvent>()));
    }

    private void ItemReadAnswers(Result<IEnumerable<ExecutionItem>> answer)
        => _gateway
            .Setup(g => g.Execute<IEnumerable<ExecutionItem>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((c, _, _) => _itemQueries.Add(c))
            .ReturnsAsync(answer);

    private ExecutionTrackingService Tracker(string caller)
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(Caller(caller));
        return new ExecutionTrackingService(
            new StubGatewayProvider(_gateway.Object), NullLoggerFactory.Instance, accessor.Object, new ExecutionReachStore().Scopes(accessor.Object), "OpsDb", 3);
    }

    // The callers the feature speaks of: the system, a person acting in a tenant, in no tenant, or in the global tenant (a tenant of its own, with the claim).
    private static IAuthenticationContext Caller(string caller)
    {
        if (string.Equals(caller, "the system", StringComparison.Ordinal))
            return new SystemAuthenticationContext();

        const string ActingIn = "a caller acting in ";
        Assert.StartsWith(ActingIn, caller, StringComparison.Ordinal);
        var tenant = caller[ActingIn.Length..];
        var global = string.Equals(tenant, "the global tenant", StringComparison.Ordinal);
        var context = new Mock<IAuthenticationContext>();
        context.SetupGet(c => c.ActiveTenantId).Returns(
            string.Equals(tenant, "no tenant", StringComparison.Ordinal) ? null : global ? Guid.NewGuid() : Tenants[tenant]);
        context.SetupGet(c => c.IsSystemContext).Returns(false);
        context.SetupGet(c => c.Claims).Returns(global
            ? new Dictionary<string, object>(StringComparer.Ordinal) { ["globalTenant"] = "true" }
            : new Dictionary<string, object>(StringComparer.Ordinal));
        return context.Object;
    }

    private ExecutionItem? InsertedItem()
        => _writes.OfType<InsertCommand<ExecutionItem>>().SelectMany(c => c.Data).SingleOrDefault();

    private FilterExpression? Filter() => ((QueryCommand<ExecutionItem>)Assert.Single(_itemQueries)).Filter as FilterExpression;

    private void AssertFilterHolds(string property, Guid value)
        => Assert.Contains(Conditions(Filter()?.Root), c => string.Equals(c.PropertyName, property, StringComparison.Ordinal) && Equals(c.Value, value));

    // Every condition of the filter's tree, its groups opened.
    private static IEnumerable<FilterCondition> Conditions(IFilterNode? node)
        => node is FilterGroup g ? g.Nodes.SelectMany(Conditions) : node is FilterCondition c ? [c] : [];
}
