using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Results;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Tests.Workspaces;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-3668: the workspace an organization asks for is made from the template it names, with the id the organization names, in the organization's tenant, with every lifecycle value
/// stated and its own permissions, and a failure to give it permissions leaves no workspace behind.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class DefaultWorkspaceOfOrganizationTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid CallerTenant = Guid.NewGuid();
    private static readonly Guid Organization = Guid.NewGuid();
    private static readonly Guid Workspace = Guid.NewGuid();
    private static readonly Guid Owner = Guid.NewGuid();

    private sealed class Accessor : IAuthenticationContextAccessor
    {
        public IAuthenticationContext? Current { get; set; }
    }

    private static NewOrganization Request(string name, string? template = null)
        => new(Tenant, name, "slug", new NewOrganizationWorkspace(Owner, template)) { DefaultWorkspaceId = Workspace };

    private sealed class Fixture
    {
        public Mock<IWorkspaceConfigurationProvider> Workspaces { get; } = new();

        public Mock<IWorkspacePermissions> Permissions { get; } = new();

        public Accessor Authentication { get; } = new();

        public IWorkspaceImplementationConfiguration? Saved { get; set; }

        public Guid? TenantWhenSaved { get; set; }

        public DefaultWorkspaceOfOrganization Maker => new(
            new WorkspaceWriter(Workspaces.Object, [new PermissionsOfWorkspace(Permissions.Object)]),
            new WorkspaceTemplates(
                WorkspaceTemplateDoubles.Reading(
                    WorkspaceTemplateDoubles.Template("Data", isDefault: true), WorkspaceTemplateDoubles.Template("Records", isOffered: false, itemTypes: "Document")),
                WorkspaceTemplateDoubles.Limit(null)),
            Authentication);
    }

    private static Result Outcome(bool succeeds, string reason) => succeeds ? Result.Succeeded() : Failure.From(new GenericMessage(reason));

    private static Fixture Holding(bool saves = true, bool permits = true, bool removes = true)
    {
        var fixture = new Fixture();
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.ActiveTenantId).Returns(CallerTenant);
        fixture.Authentication.Current = caller.Object;

        fixture.Workspaces
            .Setup(w => w.Create(It.IsAny<IWorkspaceImplementationConfiguration>(), "Workspace", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((IWorkspaceImplementationConfiguration saved, string _, string _, string _, CancellationToken _) =>
            {
                fixture.Saved = saved;
                fixture.TenantWhenSaved = fixture.Authentication.Current?.ActiveTenantId;
            })
            .ReturnsAsync(Outcome(saves, "the workspace could not be saved"));
        fixture.Workspaces.Setup(w => w.Get(Workspace, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => fixture.Saved is { } saved
                ? Result<IWorkspaceImplementationConfiguration>.Succeeded(saved)
                : Result<IWorkspaceImplementationConfiguration>.NoValue());
        fixture.Workspaces.Setup(w => w.Delete(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Outcome(removes, "the workspace could not be removed"));
        fixture.Permissions.Setup(p => p.Create(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Outcome(permits, "the permissions could not be made"));
        fixture.Permissions.Setup(p => p.Remove(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Outcome(removes, "the permissions could not be removed"));
        return fixture;
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    [InlineData("Data", "DataSet")]
    [InlineData("Records", "Document")]
    public async Task TheWorkspaceIsMadeFromTheTemplateAskedForNamedForTheOrganizationAndMadeWithTheIdItNames(string template, string holds)
    {
        var fixture = Holding();

        var made = await fixture.Maker.Make(Request("AFC", template), Organization, TestContext.Current.CancellationToken);

        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        fixture.Saved!.Id.ShouldBe(Workspace);
        fixture.Saved.ItemTypes.ShouldHaveSingleItem().Name.ShouldBe(holds);
        fixture.Saved.Roles.Select(role => role.Name).ShouldBe(["Contributor", "Consumer", "Observer"]);
        fixture.Saved.Name.ShouldBe("AFC");
        fixture.Saved.DisplayName.ShouldBe("AFC");
        fixture.Saved.OrganizationId.ShouldBe(Organization);
        fixture.Saved.OwnerUserId.ShouldBe(Owner);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task ARequestThatNamesNoTemplateGetsTheOneThatIsTheDefault(string? template)
    {
        var fixture = Holding();

        var made = await fixture.Maker.Make(Request("AFC", template), Organization, TestContext.Current.CancellationToken);

        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        fixture.Saved!.ItemTypes.ShouldHaveSingleItem().Name.ShouldBe("DataSet");
        fixture.Saved.AcceptsPromotions.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task ATemplateTheTenantDoesNotHaveIsRefusedWhenChecked()
    {
        var fixture = Holding();

        var allowed = await fixture.Maker.Check(Request("AFC", "NoSuchTemplate"), TestContext.Current.CancellationToken);

        allowed.Code.ShouldBeOfType<WorkspaceTemplateUnknownCode>();
        fixture.Saved.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task NoTextOfTheWorkspaceSaysDefaultOrWorkspaceAndEveryLifecycleValueIsStated()
    {
        var fixture = Holding();

        var made = await fixture.Maker.Make(Request("Finance"), Organization, TestContext.Current.CancellationToken);

        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        new[] { fixture.Saved!.Name, fixture.Saved.DisplayName, fixture.Saved.Description, fixture.Saved.Purpose }
            .ShouldAllBe(text => !text!.Contains("default", StringComparison.OrdinalIgnoreCase) && !text.Contains("workspace", StringComparison.OrdinalIgnoreCase));
        fixture.Saved.Status.ShouldBe("Active");
        fixture.Saved.Visibility.ShouldBe("Private");
        fixture.Saved.JoinPolicy.ShouldBe("Closed");
        fixture.Saved.AutoApproveRole.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task TheWorkspaceIsSavedInTheOrganizationsTenantAndTheCallersContextIsPutBack()
    {
        var fixture = Holding();
        var caller = fixture.Authentication.Current;

        await fixture.Maker.Make(Request("AFC"), Organization, TestContext.Current.CancellationToken);

        fixture.TenantWhenSaved.ShouldBe(Tenant);
        fixture.Authentication.Current.ShouldBeSameAs(caller);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AWorkspaceThatCannotBeSavedMakesNoPermissions()
    {
        var fixture = Holding(saves: false);

        var made = await fixture.Maker.Make(Request("AFC"), Organization, TestContext.Current.CancellationToken);

        made.IsFailure.ShouldBeTrue();
        fixture.Permissions.Verify(p => p.Create(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task PermissionsThatCannotBeMadeLeaveNoWorkspaceBehind()
    {
        var fixture = Holding(permits: false);

        var made = await fixture.Maker.Make(Request("AFC"), Organization, TestContext.Current.CancellationToken);

        made.IsFailure.ShouldBeTrue();
        fixture.Permissions.Verify(p => p.Remove(Workspace, It.IsAny<CancellationToken>()), Times.Once);
        fixture.Workspaces.Verify(w => w.Delete(Workspace, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task RemovingTheWorkspaceRemovesItsPermissionsAndItself()
    {
        var fixture = Holding();
        await fixture.Maker.Make(Request("AFC"), Organization, TestContext.Current.CancellationToken);

        var removed = await fixture.Maker.Remove(Request("AFC"), Organization, TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBeTrue(removed.CurrentMessage);
        fixture.Permissions.Verify(p => p.Remove(Workspace, It.IsAny<CancellationToken>()), Times.Once);
        fixture.Workspaces.Verify(w => w.Delete(Workspace, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task RemovingAWorkspaceThatWasNeverMadeIsASuccessAndDeletesNothing()
    {
        var fixture = Holding();

        var removed = await fixture.Maker.Remove(Request("AFC"), Organization, TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBeTrue(removed.CurrentMessage);
        fixture.Workspaces.Verify(w => w.Delete(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
