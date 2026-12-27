using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Fdw.Services.Settings.Configuration;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Settings.Tests.Steps;

/// <summary>The steps of PlatformSettingRoutes.feature (FDW-8356).</summary>
[Binding]
internal sealed class PlatformSettingRoutesSteps
{
    private readonly PlatformSettingRoutesScenario _scenario;

    public PlatformSettingRoutesSteps(PlatformSettingRoutesScenario scenario) => _scenario = scenario;

    [Given("the server holds no record of any setting")]
    public void GivenTheServerHoldsNoRecord() => _scenario.Server.ShouldBeEmpty();

    [Given("the server's record of {string} states {string} and is switched off")]
    public void GivenTheRecordIsSwitchedOff(string name, string value) => _scenario.Server.Add(new ServerSettingImplementationConfiguration
    {
        Id = Guid.NewGuid(), Name = name, DataType = "String", SettingValue = value, IsActive = false,
    });

    [Given("the tenant has locked its own {string} for {string}")]
    public void GivenTheTenantHasLocked(string value, string name) => _scenario.TenantLocked(name, value);

    [Given("the server's settings cannot be read by the routes")]
    public void GivenTheServerCannotBeRead() => _scenario.ServerUnreadable = true;

    [Given("no description can be read")]
    public void GivenNoDescriptionCanBeRead() => _scenario.DescriptionsUnreadable = true;

    [When("a platform administrator sets {string} to {string} and locks it")]
    public Task WhenThePlatformIsSet(string name, string value) => _scenario.SetPlatform(name, value);

    [When("a platform administrator sets a tenant's {string} to {string}")]
    public Task WhenATenantIsSet(string name, string value) => _scenario.SetTenant(name, value);

    [When("a platform administrator lifts the tenant's lock on {string}")]
    public Task WhenATenantsLockIsLifted(string name) => _scenario.LiftTenant(name);

    [When("an administrator updates the server setting {string} to {string}")]
    public Task WhenTheServerSettingIsUpdated(string name, string value) => _scenario.UpdateServer(name, value, isActive: null);

    [When("an administrator updates the server setting {string} to {string} and makes it active")]
    public Task WhenTheServerSettingIsUpdatedAndMadeActive(string name, string value) => _scenario.UpdateServer(name, value, isActive: true);

    [Then("the settings route answers {int}")]
    public void ThenTheRouteAnswers(int status) => _scenario.Status.ShouldBe(status);

    [Then("the settings route answers {int} with the code {string}")]
    public void ThenTheRouteAnswersWithTheCode(int status, string code)
    {
        _scenario.Status.ShouldBe(status);
        _scenario.Body.GetProperty("code").GetString().ShouldBe(code);
    }

    [Then("the server holds an active, locked record of {string} that states {string}")]
    public void ThenAnActiveLockedRecord(string name, string value) => Holds(name, value, active: true, locked: true);

    [Then("the server holds an active, unlocked record of {string} that states {string}")]
    public void ThenAnActiveUnlockedRecord(string name, string value) => Holds(name, value, active: true, locked: false);

    [Then("the server holds a switched-off record of {string} that states {string}")]
    public void ThenASwitchedOffRecord(string name, string value) => Holds(name, value, active: false, locked: false);

    [Then("the audit records the change with no value before")]
    public void ThenTheAuditRecordsNoValueBefore()
    {
        var entry = _scenario.Recorded.ShouldHaveSingleItem();
        entry.OldValue.ShouldBeNull();
        entry.NewValue.ShouldNotBeNull();
    }

    [Then("no setting is written")]
    public void ThenNoSettingIsWritten() => _scenario.Written.ShouldBeEmpty();

    [Then("the audit records nothing")]
    public void ThenTheAuditRecordsNothing() => _scenario.Recorded.ShouldBeEmpty();

    [Then("the answer says the value is not in force")]
    public void ThenTheAnswerSaysNotInForce() => _scenario.Body.GetProperty("notice").GetString().ShouldNotBeNull().ShouldContain("not in force");

    [Then("the answer says the description could not be read")]
    public void ThenTheAnswerSaysTheDescriptionWasNotRead() =>
        _scenario.Body.GetProperty("notice").GetString().ShouldNotBeNull().ShouldContain("description could not be read");

    [Then("the answer has no notice")]
    public void ThenTheAnswerHasNoNotice() =>
        (!_scenario.Body.TryGetProperty("notice", out var notice) || notice.ValueKind == JsonValueKind.Null).ShouldBeTrue();

    private void Holds(string name, string value, bool active, bool locked)
    {
        var record = _scenario.Server.Where(row => string.Equals(row.Name, name, StringComparison.Ordinal)).ShouldHaveSingleItem();
        record.SettingValue.ShouldBe(value);
        record.IsActive.ShouldBe(active);
        record.IsLocked.ShouldBe(locked);
    }
}
