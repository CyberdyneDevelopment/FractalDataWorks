using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Endpoints;
using Fdw.Web.Api.Tests.Endpoints.Pipelines;
using Reqnroll;

namespace Fdw.Web.Api.Tests.Endpoints.Scheduling;

/// <summary>The steps of ScheduleChangeRights.feature (FDW-11056), over the same schedule and webhook the tests use.</summary>
[Binding]
internal sealed class ScheduleChangeRightsSteps
{
    private static readonly Guid PersonA = Guid.Parse("11056000-0000-0000-0000-0000000000d1");
    private static readonly Guid PersonB = Guid.Parse("11056000-0000-0000-0000-0000000000d2");
    private static readonly Guid Grant = Guid.Parse("11056000-0000-0000-0000-0000000000c1");
    private static readonly Guid Ledger = Guid.Parse("11056000-0000-0000-0000-0000000000b2");

    private readonly ScheduleChangeRightsTests _schedules = new();
    private readonly WebhookNewSecretRightsTests _webhooks = new();
    private ScheduleImplementationConfiguration? _stored;
    private IGenericResult<ScheduleDetailDto>? _updated;
    private int _status;

    [Given("the schedule {string} runs {string} as person A")]
    public void AScheduleWithAGrant(string name, string pipeline) => Keep(ScheduleChangeRightsTests.Stored(Grant), name, pipeline);

    [Given("the schedule {string} runs {string} with its run roles only")]
    public void AScheduleWithoutAGrant(string name, string pipeline) => Keep(ScheduleChangeRightsTests.Stored(grant: null), name, pipeline);

    [When("person B selects the pipeline {string} holding the run role {string}")]
    public async Task PersonBSelects(string pipeline, string role) =>
        _updated = await _schedules.Update(_stored.ShouldNotBeNull(), PersonB, new UpdateScheduleRequest { PipelineId = Ledger, PipelineName = pipeline }, role);

    [When("person A selects the pipeline {string}")]
    public async Task PersonASelects(string pipeline) =>
        _updated = await _schedules.Update(_stored.ShouldNotBeNull(), PersonA, new UpdateScheduleRequest { PipelineId = Ledger, PipelineName = pipeline });

    [When("person B changes its time and switches it off")]
    public async Task PersonBChangesTheTime() =>
        _updated = await _schedules.Update(_stored.ShouldNotBeNull(), PersonB, new UpdateScheduleRequest { CronExpression = "0 0 4 * * ?", IsEnabled = false });

    [Then("the schedule change is refused because it uses another person's rights")]
    public void RefusedForAnotherPerson() => Refused("ENDPOINTS10-101006");

    [Then("the schedule change is refused because of run roles the person does not hold")]
    public void RefusedForRoles() => Refused("ENDPOINTS10-101007");

    [Then("nothing of the schedule is saved")]
    public void NothingSaved() => _schedules.Saved.ShouldBeEmpty();

    [Then("the schedule change is saved and the runs still act as person A")]
    public void SavedWithTheGrant()
    {
        var updated = _updated.ShouldNotBeNull();
        updated.IsSuccess.ShouldBeTrue(updated.CurrentMessage);
        _schedules.Saved.ShouldHaveSingleItem().RunGrantId.ShouldBe(Grant);
    }

    [When("a caller holding the role {string} asks for a new secret of a webhook that runs as {string}")]
    public async Task ACallerAsks(string held, string stored) => _status = await _webhooks.NewSecret(held, stored);

    [Then("no new secret is made")]
    public void NoNewSecret()
    {
        _webhooks.Saved.ShouldBeEmpty();
        _status.ShouldBe(403);
    }

    [Then("a new secret is made")]
    public void ANewSecret()
    {
        _status.ShouldBe(200);
        _webhooks.Saved.ShouldHaveSingleItem();
    }

    private void Keep(ScheduleImplementationConfiguration stored, string name, string pipeline)
    {
        stored.Name.ShouldBe(name);
        stored.PipelineName.ShouldBe(pipeline);
        _stored = stored;
    }

    private void Refused(string code)
    {
        var updated = _updated.ShouldNotBeNull();
        updated.IsFailure.ShouldBeTrue();
        updated.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe(code);
    }
}
