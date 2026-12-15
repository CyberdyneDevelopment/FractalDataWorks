using System;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Reqnroll;

namespace Fdw.Services.Connections.Tests.Bindings;

/// <summary>The steps of TheHealthMonitorJudgesEachCheck.feature (FDW-9498); what a scenario holds is <see cref="TheHealthMonitorJudgesEachCheckScenario"/>.</summary>
[Binding]
internal sealed class TheHealthMonitorJudgesEachCheckSteps(TheHealthMonitorJudgesEachCheckScenario scenario)
{
    [Given("the connection {string} of the tenant {string}, whose probe connects")]
    public void GivenAConnectingConnection(string name, string tenant) => scenario.Probed(name, tenant, GenericResult.Success());

    [Given("the connection {string} of the tenant {string}, whose probe is refused")]
    public void GivenARefusedConnection(string name, string tenant) =>
        scenario.Probed(name, tenant, GenericResult.Failure(new GenericMessage("the server refused the login in this scenario")));

    [Given("the connection {string} of the tenant {string}, which cannot be built")]
    public void GivenAnUnbuildableConnection(string name, string tenant) =>
        scenario.NotBuilt(name, tenant, new GenericMessage("the secret of the connection could not be read in this scenario"));

    [Given("the tenant of {string} cannot be read")]
    public void GivenTheTenantCannotBeRead(string name) => scenario.TenantUnreadable(name);

    [Given("the evaluations refuse to judge {string}")]
    public void GivenTheEvaluationsRefuse(string name) => scenario.RefuseToJudge(name);

    [When("the health monitor has run its start and its first scan as the live copy")]
    public Task WhenItRunsLive() => scenario.RunStartAndFirstScan(ScriptedSlotRole.AlwaysLive());

    [When("the health monitor has run its start and its first scan as a standby copy")]
    public Task WhenItRunsStandby() => scenario.RunStartAndFirstScan(new ScriptedSlotRole(GenericResult<bool>.Success(false)));

    [Then(@"^the check of ""([^""]*)"" was judged once, as (succeeded|not succeeded), with (a latency|no latency), under the tenant ""([^""]*)""$")]
    public void ThenJudged(string name, string outcome, string latency, string tenant)
    {
        var check = Assert.Single(scenario.Judged, judged => string.Equals(judged.Name, name, StringComparison.Ordinal));
        Assert.Equal(
            (scenario.Id(name), scenario.Tenant(tenant), string.Equals(outcome, "succeeded", StringComparison.Ordinal), string.Equals(latency, "a latency", StringComparison.Ordinal)),
            (check.SubjectId, check.TenantId, check.Succeeded, check.Latency.HasValue));
    }

    [Then("no check was judged")]
    public void ThenNoneJudged() => Assert.Empty(scenario.Judged);

    [Then("the health store kept {int} check(s) of {string}")]
    public void ThenKept(int count, string name) => Assert.Equal(count, scenario.Recorded(name));

    [Then("the monitor said {int} time(s) that a connection's tenant could not be read")]
    public void ThenTenantNotRead(int times) => Assert.Equal(times, scenario.Logged(TheHealthMonitorJudgesEachCheckScenario.TenantNotReadEvent));

    [Then("the monitor said {int} time(s) that a check was not judged")]
    public void ThenNotJudged(int times) => Assert.Equal(times, scenario.Logged(TheHealthMonitorJudgesEachCheckScenario.NotJudgedEvent));
}
