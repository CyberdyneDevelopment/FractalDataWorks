using System;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Services.Workspaces.Results;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>The steps of the implementation a workspace is made with and the routes that read or change it (FDW-9443).</summary>
[Binding]
public sealed class WorkspaceImplementationSteps(OwnedWorkspaceWorld world)
{
    [Given("the workspace names the implementation {string}")]
    public void TheWorkspaceNamesTheImplementation(string implementation) => world.StoredImplementation = implementation;

    [Given("the workspace names no implementation")]
    public void TheWorkspaceNamesNoImplementation() => world.StoredImplementation = null;

    [When("a workspace member states the implementation {string}")]
    public Task AMemberStatesTheImplementation(string implementation) => world.ChangeImplementation(OwnedWorkspaceCaller.Member, implementation);

    [When("a workspace member changes it and leaves the implementation out")]
    public Task AMemberLeavesTheImplementationOut() => world.ChangeImplementation(OwnedWorkspaceCaller.Member, null);

    [Then("the update is made and answers {int}")]
    public void TheUpdateIsMade(int status)
    {
        world.ImplementationAnswer.ShouldNotBeNull().IsSuccess.ShouldBeTrue(world.ImplementationAnswer.CurrentMessage);
        world.ImplementationStatus.ShouldBe(status);
        world.Changes.ShouldHaveSingleItem().ShouldBe("save");
    }

    [Then("the implementation change is refused with {int}")]
    public void TheImplementationChangeIsRefused(int status)
    {
        world.ImplementationAnswer.ShouldNotBeNull().Code.ShouldBeOfType<WorkspaceImplementationChangeRefusedCode>();
        world.ImplementationStatus.ShouldBe(status);
        world.Changes.ShouldBeEmpty();
    }

    [Then("the implementation is refused as unknown with {int}")]
    public void TheImplementationIsRefusedAsUnknown(int status)
    {
        world.ImplementationAnswer.ShouldNotBeNull().Code.ShouldBeOfType<WorkspaceImplementationUnknownCode>();
        world.ImplementationStatus.ShouldBe(status);
        world.Changes.ShouldBeEmpty();
    }

    [Then("the workspace is refused as having no registered implementation with {int}")]
    public void TheWorkspaceIsRefusedAsHavingNoImplementation(int status)
    {
        world.ImplementationAnswer.ShouldNotBeNull().Code.ShouldBeOfType<WorkspaceImplementationUnregisteredCode>();
        world.ImplementationStatus.ShouldBe(status);
        world.Changes.ShouldBeEmpty();
    }

    [Given("a development workspace and a data workspace, both of which the caller may view")]
    public void ADevelopmentAndADataWorkspace() => world.ListsTwoTypes = true;

    [When("a workspace is created stating the implementation {string}")]
    public Task ACreateStatesTheImplementation(string implementation) => world.CreateWithImplementation(OwnedWorkspaceCaller.TenantAdministrator, implementation);

    [When("a workspace is created stating no implementation")]
    public Task ACreateStatesNoImplementation() => world.CreateWithImplementation(OwnedWorkspaceCaller.TenantAdministrator, string.Empty);

    [When("a workspace member lists the workspaces")]
    public Task AMemberListsTheWorkspaces() => world.ListOfImplementation(OwnedWorkspaceCaller.Member, null);

    [When("a workspace member lists the workspaces of the implementation {string}")]
    public Task AMemberListsTheWorkspacesOfTheImplementation(string implementation) => world.ListOfImplementation(OwnedWorkspaceCaller.Member, implementation);

    [Then("the workspace is made and read back as a {string} workspace")]
    public void TheWorkspaceIsMadeAndReadBack(string implementation)
    {
        world.CreateAnswer.ShouldNotBeNull().IsSuccess.ShouldBeTrue(world.CreateAnswer.CurrentMessage);
        world.CreateStatus.ShouldBe(200);
        world.Created.ShouldNotBeNull().Implementation.ShouldBe(implementation);
        world.CreateAnswer.Value.ShouldNotBeNull().Implementation.ShouldBe(implementation);
        world.Changes.ShouldHaveSingleItem().ShouldBe("save");
    }

    [Then("the create is refused as an unknown implementation with {int}")]
    public void TheCreateIsRefusedAsUnknown(int status)
    {
        world.CreateAnswer.ShouldNotBeNull().Code.ShouldBeOfType<WorkspaceImplementationUnknownCode>();
        world.CreateStatus.ShouldBe(status);
        world.Created.ShouldBeNull();
        world.Changes.ShouldBeEmpty();
    }

    [Then("the create is refused as not stating an implementation with {int}")]
    public void TheCreateIsRefusedAsNotStated(int status)
    {
        world.CreateAnswer.ShouldNotBeNull().Code.ShouldBeOfType<WorkspaceImplementationNotStatedCode>();
        world.CreateStatus.ShouldBe(status);
        world.Created.ShouldBeNull();
        world.Changes.ShouldBeEmpty();
    }

    [Then("the list names only {string}")]
    public void TheListNamesOnly(string names)
    {
        world.ListAnswer.ShouldNotBeNull().IsSuccess.ShouldBeTrue(world.ListAnswer.CurrentMessage);
        world.ListStatus.ShouldBe(200);
        string.Join(", ", world.ListAnswer.Value.ShouldNotBeNull().OrderBy(name => name, StringComparer.Ordinal)).ShouldBe(names);
    }

    [Then("the list is refused as an unknown implementation with {int}")]
    public void TheListIsRefusedAsUnknown(int status)
    {
        world.ListAnswer.ShouldNotBeNull().Code.ShouldBeOfType<WorkspaceImplementationUnknownCode>();
        world.ListStatus.ShouldBe(status);
    }
}
