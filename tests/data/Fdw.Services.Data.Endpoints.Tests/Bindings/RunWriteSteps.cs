using System.Threading.Tasks;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>The steps of the runs that write data a workspace owns (FDW-8482).</summary>
[Binding]
public sealed class RunWriteSteps(OwnedWorkspaceWorld world)
{
    [Given("the workspace owns the path and not the container")]
    public void TheWorkspaceOwnsThePath() => world.OwnsThePath = true;

    [Given("the run states the path in capital letters")]
    public void TheRunStatesThePathInCapitals() => world.StatedPath = world.StatedPath.ToUpperInvariant();

    [Given("nobody owns the container")]
    public void NobodyOwnsTheContainer() => world.OwnedByNobody = true;

    [Given("the record cannot be kept")]
    public void TheRecordCannotBeKept() => world.RecordFails = true;

    [When("a run by a member of the workspace writes {string}")]
    public Task ARunByAMember(string container) => world.Run(OwnedWorkspaceCaller.Member, container);

    [When("a run by a tenant administrator outside the workspace writes {string}")]
    public Task ARunByATenantAdministrator(string container) => world.Run(OwnedWorkspaceCaller.TenantAdministrator, container);

    [When("a run by a platform administrator outside the workspace writes {string}")]
    public Task ARunByAPlatformAdministrator(string container) => world.Run(OwnedWorkspaceCaller.PlatformAdministrator, container);

    [When("a run by a data writer outside the workspace writes {string}")]
    public Task ARunByADataWriter(string container) => world.Run(OwnedWorkspaceCaller.StoreWriter, container);

    [Then("the run is admitted")]
    public void TheRunIsAdmitted() => world.RunAnswer.ShouldNotBeNull().IsSuccess.ShouldBeTrue(world.RunAnswer?.CurrentMessage);

    [Then("the run is refused")]
    public void TheRunIsRefused() => world.RunAnswer.ShouldNotBeNull().IsFailure.ShouldBeTrue();

    [Then("the refusal of the run states {string}")]
    public void TheRefusalOfTheRunStates(string words) => world.RunAnswer.ShouldNotBeNull().CurrentMessage.ShouldNotBeNull().ShouldContain(words);
}
