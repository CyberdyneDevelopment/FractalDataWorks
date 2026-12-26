using System;
using System.Linq;
using System.Threading.Tasks;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>The steps of the changes of a workspace that owns data (FDW-8121).</summary>
[Binding]
public sealed class OwnedWorkspaceChangeSteps(OwnedWorkspaceWorld world)
{
    [Given("a workspace that owns a container of a shared data store")]
    public void AWorkspaceThatOwnsAContainer() => world.Recorded.ShouldBeEmpty();

    [Given("the host does not have the type of the item the workspace owns")]
    public void TheHostDoesNotHaveTheType() => world.OwnedType = "RetiredThing";

    [Given("the setting for changes by non-members is {string}")]
    public void TheSettingIs(string value) => world.Setting = value;

    [Given("the setting for changes by non-members cannot be read")]
    public void TheSettingCannotBeRead() => world.SettingUnreadable = true;

    [Given("the write of the change fails")]
    public void TheWriteOfTheChangeFails() => world.WriteFails = true;

    [When("^a tenant administrator outside the workspace (.*)$")]
    public Task ATenantAdministrator(string change) => world.Make(OwnedWorkspaceCaller.TenantAdministrator, change);

    [When("^a platform administrator outside the workspace (.*)$")]
    public Task APlatformAdministrator(string change) => world.Make(OwnedWorkspaceCaller.PlatformAdministrator, change);

    [When("^a member of the workspace (.*)$")]
    public Task AMember(string change) => world.Make(OwnedWorkspaceCaller.Member, change);

    [Then("the change is made")]
    public void TheChangeIsMade() => world.Changes.ShouldNotBeEmpty();

    [Then("the record is {string} marked as failed")]
    public void TheRecordIsMarkedAsFailed(string kind) =>
        world.Recorded.Select(entry => entry.ChangeKind).ShouldBe([kind, string.Concat(kind, "Failed")]);

    [Then("the only change made is {string}")]
    public void TheOnlyChangeMadeIs(string change) => world.Changes.ShouldHaveSingleItem().ShouldBe(change);

    [Then("the change is refused")]
    public void TheChangeIsRefused() => world.Changes.ShouldBeEmpty();

    [Then("the record is {string}")]
    public void TheRecordIs(string kind)
    {
        if (string.Equals(kind, "none", StringComparison.Ordinal))
            world.Recorded.ShouldBeEmpty();
        else
            world.Recorded.ShouldHaveSingleItem().ChangeKind.ShouldBe(kind);
    }
}
