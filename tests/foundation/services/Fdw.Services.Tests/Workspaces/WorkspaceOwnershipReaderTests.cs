using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Workspaces;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Services.Organizations.Configuration;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// Verifies that a workspace's ownership names the tenant that owns it and, read through the workspace's own organization, the
/// organization that names it as its default (FDW-1101, FDW-3668): a name is unique within a tenant only, so a caller who sees
/// several tenants needs both.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class WorkspaceOwnershipReaderTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Organization = Guid.NewGuid();

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Workspaces")]
    public async Task NamesTheOrganizationWhoseDefaultItIs()
    {
        var workspace = Workspace();
        var organization = new OrganizationImplementationConfiguration { Id = Organization, Name = "AFC", TenantId = Tenant, DefaultWorkspaceId = workspace.Id };

        var result = await WorkspaceOwnershipReader.Read(Organizations(organization), workspace, NullLogger<WorkspaceOwnershipReaderTests>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.TenantId.ShouldBe(Tenant);
        resultValue.DefaultFor.ShouldBeSameAs(organization);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Workspaces")]
    public async Task NamesNoOrganizationWhenTheDefaultIsAnotherWorkspace()
    {
        var workspace = Workspace();
        var organization = new OrganizationImplementationConfiguration { Id = Organization, Name = "AFC", TenantId = Tenant, DefaultWorkspaceId = Guid.NewGuid() };

        var result = await WorkspaceOwnershipReader.Read(Organizations(organization), workspace, NullLogger<WorkspaceOwnershipReaderTests>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.DefaultFor.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Workspaces")]
    public async Task RefusesAWorkspaceReadWithNoTenant()
    {
        var workspace = Workspace();
        workspace.TenantId = null;

        var result = await WorkspaceOwnershipReader.Read(
            Organizations(new OrganizationImplementationConfiguration()), workspace, NullLogger<WorkspaceOwnershipReaderTests>.Instance, TestContext.Current.CancellationToken);

        // The column is NOT NULL; a read without it is a defect to surface, never a tenant to invent.
        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Workspaces")]
    public async Task RefusesAWorkspaceThatNamesNoOrganization()
    {
        var workspace = Workspace();
        workspace.OrganizationId = Guid.Empty;
        var organizations = new Mock<IOrganizationConfigurationProvider>();

        var result = await WorkspaceOwnershipReader.Read(organizations.Object, workspace, NullLogger<WorkspaceOwnershipReaderTests>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        organizations.Verify(provider => provider.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Workspaces")]
    public async Task PassesOnAnOrganizationReadThatFailed()
    {
        var organizations = new Mock<IOrganizationConfigurationProvider>();
        organizations
            .Setup(provider => provider.Get(Organization, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("organization unavailable")));

        var result = await WorkspaceOwnershipReader.Read(organizations.Object, Workspace(), NullLogger<WorkspaceOwnershipReaderTests>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AnOrganizationThatIsNotThereIsNotFoundAndNeverAWorkspaceThatIsNoDefault()
    {
        var result = await WorkspaceOwnershipReader.Read(Organizations(null), Workspace(), NullLogger<WorkspaceOwnershipReaderTests>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        FailureCategory.IsMissing(result).ShouldBeTrue();
    }

    private static WorkspaceConfiguration Workspace()
        => new() { Id = Guid.NewGuid(), Name = "afc-default", TenantId = Tenant, OrganizationId = Organization };

    private static IOrganizationConfigurationProvider Organizations(IOrganizationImplementationConfiguration? organization)
    {
        var organizations = new Mock<IOrganizationConfigurationProvider>();
        organizations
            .Setup(provider => provider.Get(Organization, It.IsAny<CancellationToken>()))
            .ReturnsAsync(organization is null ? Result<IOrganizationImplementationConfiguration>.NoValue() : Result<IOrganizationImplementationConfiguration>.Succeeded(organization));
        return organizations.Object;
    }
}
