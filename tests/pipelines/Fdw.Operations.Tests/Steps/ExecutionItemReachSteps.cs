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
    private static readonly Guid Person = Guid.Parse("0f000000-0000-0000-0000-000000000001");
    private static readonly Guid Stranger = Guid.Parse("0f000000-0000-0000-0000-000000000003");

    /// <summary>The principal the callers speak of as a member of the global tenant.</summary>
    internal static readonly Guid Member = Guid.Parse("0f000000-0000-0000-0000-000000000002");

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
        ["a person with the global claim"] = () => Token(Person, Global, true),
        ["a global tenant token of a member"] = () => Token(Member, Global, false),
        ["a global tenant token of no member"] = () => Token(Stranger, Global, false),
        ["a token of tenant B of a global member"] = () => Token(Member, TenantB, false),
        ["a caller acting in the system tenant"] = () => Token(Person, System, false),
        ["the relayed view of the system tenant"] = () => new TenantRunAuthenticationContext(System, "relayed-tenant-lookup", System, [], []),
    };

    private readonly ExecutionItemReachScenario _scenario;
    private readonly GenericMessage _storeFailure = new("the operational store is away");
    private readonly GenericMessage _settingFailure = new("the settings store is away");
    private readonly GenericMessage _membershipFailure = new("the membership store is away");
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
        => _scenario.Last = (await Tracker().GetItem(_scenario.Items[item].Id, TestContext.Current.CancellationToken)).WithoutValue();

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
        var events = await Tracker().GetEvents(id, TestContext.Current.CancellationToken);
        _scenario.Events = events;
        _scenario.Last = events.WithoutValue();
    }

    [When("the caller lists the executions")]
    public async Task WhenTheCallerListsTheExecutions()
    {
        var listed = await Tracker().ListExecutions(cancellationToken: TestContext.Current.CancellationToken);
        _scenario.Last = listed.WithoutValue();
        _listed = listed.HasSucceeded(out var listedValue) ? [.. listedValue!.Items.Select(i => i.Name)] : [];
    }

    [When("the caller lists the children of the item {string}")]
    public async Task WhenTheCallerListsTheChildren(string item)
    {
        var listed = await Tracker().GetChildren(_scenario.Items[item].Id, TestContext.Current.CancellationToken);
        _scenario.Last = listed.WithoutValue();
        _listed = listed.HasSucceeded(out var listedValue) ? [.. listedValue!.Select(i => i.Name)] : [];
    }

    [When("the caller records a root item for the tenant {string}")]
    public async Task WhenTheCallerRecordsARootItem(string tenant)
    {
        _scenario.ItemsBefore = _scenario.Store.Items.Count;
        _scenario.Last = (await Tracker().CreateItem(ExecutionItemTypes.Job, "Run", Tenants[tenant], subjectId: Guid.CreateVersion7(), dueAt: null, cancellationToken: TestContext.Current.CancellationToken)).WithoutValue();
    }

    [When("the caller records an item under the item {string} for the tenant {string}")]
    public async Task WhenTheCallerRecordsAnItemUnder(string item, string tenant)
    {
        _scenario.ItemsBefore = _scenario.Store.Items.Count;
        _scenario.Last = (await Tracker().CreateItem(
            ExecutionItemTypes.Job, "Child", Tenants[tenant], subjectId: Guid.CreateVersion7(), dueAt: null, parentId: _scenario.Items[item].Id, cancellationToken: TestContext.Current.CancellationToken)).WithoutValue();
    }

    [When("the caller records a root item stating no tenant")]
    public async Task WhenTheCallerRecordsARootItemStatingNoTenant()
    {
        _scenario.ItemsBefore = _scenario.Store.Items.Count;
        _scenario.Last = (await Tracker().CreateItem(ExecutionItemTypes.Job, "Run", tenantId: null, subjectId: Guid.CreateVersion7(), dueAt: null, cancellationToken: TestContext.Current.CancellationToken)).WithoutValue();
    }

    [When("the caller records an item under the item {string} stating no tenant")]
    public async Task WhenTheCallerRecordsAnItemUnderStatingNoTenant(string item)
    {
        _scenario.ItemsBefore = _scenario.Store.Items.Count;
        _scenario.Last = (await Tracker().CreateItem(
            ExecutionItemTypes.Job, "Child", tenantId: null, subjectId: Guid.CreateVersion7(), dueAt: null, parentId: _scenario.Items[item].Id, cancellationToken: TestContext.Current.CancellationToken)).WithoutValue();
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
        _scenario.Events.ShouldNotBeNull().ShouldHaveSucceeded().ShouldNotBeNull().ShouldHaveSingleItem();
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

    [Given("the server setting {string} states {string}")]
    [When("the server setting {string} states {string}")]
    public void GivenTheServerSettingStates(string setting, string value) => _scenario.Reach.State(setting, value);

    [Given("the server setting {string} states {string} in a row that is not active")]
    public void GivenTheServerSettingStatesInAnInactiveRow(string setting, string value) => _scenario.Reach.State(setting, value, active: false);

    [Given("the host declares {string} as true")]
    public void GivenTheHostDeclares(string setting) => _scenario.Reach.Declared[setting] = true;

    [Given("every read of the server settings fails")]
    public void GivenEveryReadOfTheServerSettingsFails() => _scenario.Reach.SettingFailure = _settingFailure;

    [Given("every read of the memberships fails")]
    public void GivenEveryReadOfTheMembershipsFails() => _scenario.Reach.MembershipFailure = _membershipFailure;

    [Given("the host reads no memberships")]
    public void GivenTheHostReadsNoMemberships() => _scenario.Reach.ReadsMemberships = false;

    [When("the reach among other rows is asked")]
    public async Task WhenTheReachAmongOtherRowsIsAsked()
    {
        var accessor = new ExecutionItemReachAccessor(_scenario.Caller);
        var reach = await _scenario.Reach.Scopes(accessor).ToReachRows(_scenario.Caller, TestContext.Current.CancellationToken);
        reach.HasSucceeded(out var reachValue).ShouldBeTrue(reach.CurrentMessage);
        _scenario.RowsReach = reachValue;
    }

    [When("the host reports its widened reach")]
    public async Task WhenTheHostReportsItsWidenedReach()
    {
        var accessor = new ExecutionItemReachAccessor(null);
        _scenario.Last = await _scenario.Reach.Scopes(accessor, _scenario.Log).ReportWidenedReach(TestContext.Current.CancellationToken);
    }

    [Then("the rows of the tenant {string} are reached")]
    public void ThenTheRowsAreReached(string tenant) => _scenario.RowsReach.ShouldNotBeNull().Reaches(Tenants[tenant]).ShouldBeTrue();

    [Then("the rows of the tenant {string} are not reached")]
    public void ThenTheRowsAreNotReached(string tenant) => _scenario.RowsReach.ShouldNotBeNull().Reaches(Tenants[tenant]).ShouldBeFalse();

    [Then("the cancel of the item {string} is written")]
    public void ThenTheCancelOfTheItemIsWritten(string item)
    {
        Last().IsSuccess.ShouldBeTrue(Last().CurrentMessage);
        _scenario.Store.WrittenStates[_scenario.Items[item].Id].ShouldBe(ExecutionStateTypes.Cancelled.Name);
    }

    [Then("the read is refused with the code {string}")]
    [Then("the choice is refused with the code {string}")]
    [Then("the report is refused with the code {string}")]
    public void ThenItIsRefusedWithTheCode(string code) => ThenTheRecordIsRefusedWithTheCode(code);

    [Then("the answer is the setting read's failure")]
    [Then("the report answers the setting read's failure")]
    public void ThenTheAnswerIsTheSettingReadsFailure() => ThenTheAnswerCarries(_settingFailure);

    [Then("the answer is the membership read's failure")]
    public void ThenTheAnswerIsTheMembershipReadsFailure() => ThenTheAnswerCarries(_membershipFailure);

    [Then("no server setting was read")]
    public void ThenNoServerSettingWasRead() => _scenario.Reach.SettingReads.ShouldBe(0);

    [Then("the report succeeds")]
    public void ThenTheReportSucceeds() => Last().IsSuccess.ShouldBeTrue(Last().CurrentMessage);

    [Then("the log says the setting {string} is on")]
    public void ThenTheLogSaysTheSettingIsOn(string setting)
        => _scenario.Log.Lines.ShouldContain(line => line.Contains($"'{setting}' is on", StringComparison.Ordinal));

    [Then("the log does not say the setting {string} is on")]
    public void ThenTheLogDoesNotSayTheSettingIsOn(string setting)
        => _scenario.Log.Lines.ShouldNotContain(line => line.Contains($"'{setting}' is on", StringComparison.Ordinal));

    private void ThenTheAnswerCarries(GenericMessage cause)
    {
        Last().IsSuccess.ShouldBeFalse();
        FailureCategory.IsMissing(Last()).ShouldBeFalse(Last().CurrentMessage);
        Last().Messages.Select(m => m.Message).ShouldContain(cause.Message);
    }

    private static ClaimsPrincipalAuthenticationContext Token(Guid principal, Guid tenant, bool globalClaim)
    {
        List<Claim> claims = [new(ClaimDefinitions.sub.Name, principal.ToString("D")), new(ClaimDefinitions.tenantId.Name, tenant.ToString("D"))];
        if (globalClaim)
            claims.Add(new Claim(ClaimDefinitions.globalTenant.Name, "true"));
        return new ClaimsPrincipalAuthenticationContext(new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer")));
    }

    private Result Last() => _scenario.Last.ShouldNotBeNull();

    private ExecutionTrackingService Tracker()
    {
        var accessor = new ExecutionItemReachAccessor(_scenario.Caller);
        return new(_scenario.Store.Gateways, NullLoggerFactory.Instance, accessor, _scenario.Reach.Scopes(accessor), "OpsDb", 3);
    }
}
