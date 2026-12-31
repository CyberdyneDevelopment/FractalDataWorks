using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Endpoints;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Services.Organizations.Configuration;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-2338: a workspace may sit in an organization, and the organization must be one of the workspace's own tenant.
/// An organization that does not exist and one of another tenant are refused alike.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class WorkspaceOrganizationCheckTests
{
    private static readonly Guid Tenant = Guid.NewGuid();

    [Fact]
    public async Task AnOrganizationOfTheTenantIsAccepted()
    {
        var organization = new OrganizationImplementationConfiguration { Id = Guid.NewGuid(), TenantId = Tenant };

        var result = await Check(Organizations(organization), organization.Id, Tenant);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
    }

    [Fact]
    public async Task AnOrganizationOfAnotherTenantIsRefused()
    {
        var organization = new OrganizationImplementationConfiguration { Id = Guid.NewGuid(), TenantId = Guid.NewGuid() };

        var result = await Check(Organizations(organization), organization.Id, Tenant);

        result.Code.ShouldBeOfType<WorkspaceOrganizationInvalidCode>();
    }

    [Fact]
    public async Task AnUnknownOrganizationIsRefusedForTheSameReasonAsOneOfAnotherTenant()
    {
        var elsewhere = new OrganizationImplementationConfiguration { Id = Guid.NewGuid(), TenantId = Guid.NewGuid() };
        var other = await Check(Organizations(elsewhere), elsewhere.Id, Tenant);
        var unknown = await Check(Organizations(null), Guid.NewGuid(), Tenant);

        unknown.Code.ShouldBeOfType<WorkspaceOrganizationInvalidCode>();
        Reason(unknown).ShouldBe(Reason(other));
    }

    [Fact]
    public async Task ATenantThatIsNotKnownRefusesInsteadOfAssumingOne()
    {
        var organization = new OrganizationImplementationConfiguration { Id = Guid.NewGuid(), TenantId = Tenant };

        var result = await Check(Organizations(organization), organization.Id, null);

        result.Code.ShouldBeOfType<WorkspaceOrganizationInvalidCode>();
        Reason(result).ShouldContain("tenant is not known");
    }

    [Fact]
    public async Task AReadThatFailsIsReturnedAsItIs()
    {
        var organizations = new Mock<IOrganizationConfigurationProvider>();
        organizations
            .Setup(provider => provider.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("organizations unavailable")));

        var result = await Check(organizations.Object, Guid.NewGuid(), Tenant);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldNotBeOfType<WorkspaceOrganizationInvalidCode>();
    }

    [Fact]
    public async Task ACancelledReadPassesUpAsCancelledAndIsNotTheRefusal()
    {
        // FDW-6830: only a missing organization is refused; a cancelled read passes up whole.
        var organizations = new Mock<IOrganizationConfigurationProvider>();
        organizations
            .Setup(provider => provider.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IOrganizationImplementationConfiguration>());

        var result = await Check(organizations.Object, Guid.NewGuid(), Tenant);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public void TheResponsesCarryTheOrganizationOfTheWorkspace()
    {
        var organizationId = Guid.NewGuid();
        var workspace = new WorkspaceConfiguration { Id = Guid.NewGuid(), Name = "Quakes", Implementation = WorkspaceConfigurationProvider.ImplementationName, OrganizationId = organizationId };
        var ownership = new WorkspaceOwnership(Tenant, null);

        WorkspaceResponseMapper.ToSummary(workspace, ownership).OrganizationId.ShouldBe(organizationId);
        WorkspaceResponseMapper.ToDetail(workspace, ownership, WorkspaceItemAccess.None).OrganizationId.ShouldBe(organizationId);
    }

    private static Task<Result> Check(IOrganizationConfigurationProvider organizations, Guid organizationId, Guid? tenantId)
        => WorkspaceOrganizationCheck.Check(organizations, "Quakes", organizationId, tenantId, NullLogger.Instance, TestContext.Current.CancellationToken);

    private static IOrganizationConfigurationProvider Organizations(IOrganizationImplementationConfiguration? organization)
    {
        var organizations = new Mock<IOrganizationConfigurationProvider>();
        organizations
            .Setup(provider => provider.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(organization is null ? Result<IOrganizationImplementationConfiguration>.NoValue() : Result<IOrganizationImplementationConfiguration>.Succeeded(organization));
        return organizations.Object;
    }

    // The message names the organization that was asked about, which differs between the cases compared; the reason is what is left.
    private static string Reason(Result result)
        => Regex.Replace(result.CurrentMessage ?? string.Empty, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", "<id>", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
}
