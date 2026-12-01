using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>The steps of ExecutionItemReach.feature: the real execution tracker over a store held in memory, called as one caller (FDW-7989).</summary>
[Binding]
internal sealed class ExecutionItemReachSteps
{
    private static readonly Guid Global = Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");
    private static readonly Guid System = Guid.Parse("DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD");
    private static readonly Guid TenantB = Guid.Parse("0b000000-0000-0000-0000-00000000000b");
    private static readonly Guid Pipeline = Guid.Parse("0e000000-0000-0000-0000-00000000000e");

    private static readonly Dictionary<string, Guid> Tenants = new Dictionary<string, Guid>(StringComparer.Ordinal)
    {
        ["global"] = Global,
        ["tenant B"] = TenantB,
        ["empty"] = Guid.Empty,
        ["system"] = System,
    };

    // The callers by the words the feature uses. A run is what the runner acts as for a run with no person; the relayed view is what a trigger acts as for a
    // workload whose token states no tenant (RelayedTenantView); a workload token stating a tenant is the principal its bearer token makes, with no run behind it.
    private static readonly Dictionary<string, Func<IAuthenticationContext>> Callers = new Dictionary<string, Func<IAuthenticationContext>>(StringComparer.Ordinal)
    {
        ["a run of the global tenant"] = () => new TenantRunAuthenticationContext(Pipeline, "Orders", Global, ["etl-runner"], []),
        ["the relayed view of the global tenant"] = () => new TenantRunAuthenticationContext(Global, "relayed-tenant-lookup", Global, [], []),
        ["a run of tenant B"] = () => new TenantRunAuthenticationContext(Pipeline, "Orders", TenantB, ["etl-runner"], []),
        ["a workload token stating the global tenant"] = () => new ClaimsPrincipalAuthenticationContext(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimDefinitions.sub.Name, "ak-fdw-etl-client_credentials"), new Claim(ClaimDefinitions.tenantId.Name, Global.ToString("D"))], "Bearer"))),
        ["the system"] = () => new SystemAuthenticationContext(),
    };

    private readonly ExecutionItemReachScenario _scenario;
    private readonly GenericMessage _storeFailure = new("the operational store is away");
    private List<string> _listed = [];

    public ExecutionItemReachSteps(ExecutionItemReachScenario scenario) => _scenario = scenario;

    [Given("the execution items")]
    public void GivenTheExecutionItems(DataTable items)
    {
        foreach (var row in items.Rows)
            _scenario.Items[row["item"]] = _scenario.Store.Add(row["item"], Tenants[row["tenant"]]);
    }

    [Given("the caller is {string}")]
    public void GivenTheCallerIs(string caller) => _scenario.Caller = Callers[caller]();

    [Given("the item {string} has a child {string} in tenant B")]
    public void GivenTheItemHasAChild(string item, string child)
        => _scenario.Items[child] = _scenario.Store.Add(child, TenantB, parent: _scenario.Items[item]);

    [Given("every read of the store fails")]
    public void GivenEveryReadOfTheStoreFails() => _scenario.Store.ReadFailure = _storeFailure;

    [When("the caller reads the item {string}")]
    public async Task WhenTheCallerReadsTheItem(string item)
        => _scenario.Last = await Tracker().GetItem(_scenario.Items[item].Id, TestContext.Current.CancellationToken);

    [When("the caller cancels the item {string}")]
    public async Task WhenTheCallerCancelsTheItem(string item)
        => _scenario.Last = await Tracker().TransitionState(
            _scenario.Items[item].Id, ExecutionStateTypes.Cancelled, "Cancelled by the scenario", cancellationToken: TestContext.Current.CancellationToken);

    [When("the caller completes the item {string}")]
    public async Task WhenTheCallerCompletesTheItem(string item)
        => _scenario.Last = await Tracker().Complete(_scenario.Items[item].Id, true, "Completed", cancellationToken: TestContext.Current.CancellationToken);

    [When("the caller reads the events of the item {string}")]
    public async Task WhenTheCallerReadsTheEvents(string item)
    {
        var id = _scenario.Items[item].Id;
        _scenario.Store.Events.Add(new ExecutionEvent { ExecutionItemId = id, SequenceNumber = 1, EventType = "Created" });
        _scenario.Last = await Tracker().GetEvents(id, TestContext.Current.CancellationToken);
    }

    [When("the caller lists the executions")]
    public async Task WhenTheCallerListsTheExecutions()
    {
        var listed = await Tracker().ListExecutions(cancellationToken: TestContext.Current.CancellationToken);
        _scenario.Last = listed;
        _listed = listed.IsSuccess ? [.. listed.Value!.Items.Select(i => i.Name)] : [];
    }

    [When("the caller lists the children of the item {string}")]
    public async Task WhenTheCallerListsTheChildren(string item)
    {
        var listed = await Tracker().GetChildren(_scenario.Items[item].Id, TestContext.Current.CancellationToken);
        _scenario.Last = listed;
        _listed = listed.IsSuccess ? [.. listed.Value!.Select(i => i.Name)] : [];
    }

    [When("the caller records a root item for the tenant {string}")]
    public async Task WhenTheCallerRecordsARootItem(string tenant)
    {
        _scenario.ItemsBefore = _scenario.Store.Items.Count;
        _scenario.Last = await Tracker().CreateItem(ExecutionItemTypes.Job, "Run", Tenants[tenant], cancellationToken: TestContext.Current.CancellationToken);
    }

    [When("the caller records an item under the item {string} for the tenant {string}")]
    public async Task WhenTheCallerRecordsAnItemUnder(string item, string tenant)
    {
        _scenario.ItemsBefore = _scenario.Store.Items.Count;
        _scenario.Last = await Tracker().CreateItem(
            ExecutionItemTypes.Job, "Child", Tenants[tenant], parentId: _scenario.Items[item].Id, cancellationToken: TestContext.Current.CancellationToken);
    }

    [When("the caller records a root item stating no tenant")]
    public async Task WhenTheCallerRecordsARootItemStatingNoTenant()
    {
        _scenario.ItemsBefore = _scenario.Store.Items.Count;
        _scenario.Last = await Tracker().CreateItem(ExecutionItemTypes.Job, "Run", tenantId: null, cancellationToken: TestContext.Current.CancellationToken);
    }

    [When("the caller records an item under the item {string} stating no tenant")]
    public async Task WhenTheCallerRecordsAnItemUnderStatingNoTenant(string item)
    {
        _scenario.ItemsBefore = _scenario.Store.Items.Count;
        _scenario.Last = await Tracker().CreateItem(
            ExecutionItemTypes.Job, "Child", tenantId: null, parentId: _scenario.Items[item].Id, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Then("the item is read")]
    public void ThenTheItemIsRead() => Last().IsSuccess.ShouldBeTrue(Last().CurrentMessage);

    [Then("the item is not found")]
    public void ThenTheItemIsNotFound()
    {
        Last().IsSuccess.ShouldBeFalse();
        FailureCategory.IsMissing(Last()).ShouldBeTrue(Last().CurrentMessage);
    }

    [Then("the cancel is written")]
    public void ThenTheCancelIsWritten()
    {
        Last().IsSuccess.ShouldBeTrue(Last().CurrentMessage);
        _scenario.Store.WrittenStates[_scenario.Items["own"].Id].ShouldBe(ExecutionStateTypes.Cancelled.Name);
    }

    [Then("the cancel is refused as not found, unwritten")]
    public void ThenTheCancelIsRefused()
    {
        ThenTheItemIsNotFound();
        _scenario.Store.WrittenStates.ShouldBeEmpty();
    }

    [Then("the events of the item are read")]
    public void ThenTheEventsOfTheItemAreRead()
    {
        var events = Last().ShouldBeAssignableTo<IGenericResult<IReadOnlyList<Fdw.Operations.Abstractions.Execution.IExecutionEvent>>>().ShouldNotBeNull();
        events.IsSuccess.ShouldBeTrue(events.CurrentMessage);
        events.Value.ShouldNotBeNull().ShouldHaveSingleItem();
    }

    [Then("the list holds the items {string}")]
    public void ThenTheListHoldsTheItems(string items)
    {
        Last().IsSuccess.ShouldBeTrue(Last().CurrentMessage);
        _listed.Order(StringComparer.Ordinal).ShouldBe(items.Split(", ").Order(StringComparer.Ordinal));
    }

    [Then("the record is refused with the code {string}")]
    public void ThenTheRecordIsRefusedWithTheCode(string code)
    {
        Last().IsSuccess.ShouldBeFalse();
        Last().Messages.Select(m => m.Code).ShouldContain(code);
    }

    // The status every route answers a refusal with: the one its code's category declares (ResultHttpStatusMapper reads the same), FDW-7989.
    [Then("the refusal is answered with the HTTP status {int}")]
    public void ThenTheRefusalIsAnsweredWithTheStatus(int status)
        => FailureCategory.Of(Last()).ShouldNotBeNull(Last().CurrentMessage).HttpStatus.ShouldBe(status);

    [Then("nothing is recorded")]
    public void ThenNothingIsRecorded() => _scenario.Store.Items.Count.ShouldBe(_scenario.ItemsBefore);

    [Then("the item is recorded in the tenant {string} under the item {string}")]
    public void ThenTheItemIsRecordedUnder(string tenant, string parent)
    {
        Last().IsSuccess.ShouldBeTrue(Last().CurrentMessage);
        var recorded = _scenario.Store.Items.Single(i => i.ParentExecutionItemId == _scenario.Items[parent].Id);
        recorded.TenantId.ShouldBe(Tenants[tenant]);
    }

    [Then("the answer is the store's failure")]
    public void ThenTheAnswerIsTheStoresFailure()
    {
        Last().IsSuccess.ShouldBeFalse();
        FailureCategory.IsMissing(Last()).ShouldBeFalse(Last().CurrentMessage);
        Last().Messages.Select(m => m.Message).ShouldContain(_storeFailure.Message);
    }

    private IGenericResult Last() => _scenario.Last.ShouldNotBeNull();

    private ExecutionTrackingService Tracker()
        => new(_scenario.Store.Gateways, NullLoggerFactory.Instance, new Accessor(_scenario.Caller), "OpsDb");

    private sealed class Accessor(IAuthenticationContext? caller) : IAuthenticationContextAccessor
    {
        public IAuthenticationContext? Current { get; set; } = caller;
    }
}
