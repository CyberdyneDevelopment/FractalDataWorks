using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Services.Organizations;
using Fdw.Services.Organizations.Configuration;
using Fdw.Services.Tenants;
using Fdw.Services.Tenants.Configuration;

namespace Fdw.Services.Multitenancy.Endpoints.Tests;

/// <summary>A tenant, its default organization and that organization's workspace are made by one routine, and a failure anywhere leaves none of them (FDW-5271, FDW-8710).</summary>
[Trait("Priority", "P0")]
[Trait("Category", "Multitenancy")]
public sealed class TenantCreationTests
{
    private static readonly NewOrganizationWorkspace FromData = new(Guid.NewGuid(), "Data");

    private readonly List<string> _calls = [];
    private readonly Dictionary<Guid, IOrganizationImplementationConfiguration> _organizationRows = [];
    private readonly Dictionary<Guid, ITenantImplementationConfiguration> _tenantRows = [];
    private readonly Mock<ITenantConfigurationProvider> _tenants = new();
    private readonly Mock<IOrganizationConfigurationProvider> _organizations = new();
    private readonly Mock<IDomainRecordProvider<OrganizationDomainConfiguration>> _records = new();

    public TenantCreationTests()
    {
        var global = new GlobalTenantConfiguration { Id = Guid.NewGuid(), Name = "Global", Slug = "global", Implementation = "Global" };
        _tenantRows[global.Id] = global;
        _tenants.Setup(t => t.Get(It.IsAny<CancellationToken>())).ReturnsAsync(() => Result<IReadOnlyList<ITenantImplementationConfiguration>>.Succeeded([.. _tenantRows.Values]));
        _tenants.Setup(t => t.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => _tenantRows.TryGetValue(id, out var row)
                ? Result<ITenantImplementationConfiguration>.Succeeded(row)
                : Result<ITenantImplementationConfiguration>.NoValue());
        _tenants.Setup(t => t.Create(It.IsAny<ITenantImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((ITenantImplementationConfiguration row, string _, string _, string _, CancellationToken _) => { _calls.Add("write tenant"); _tenantRows[row.Id] = row; })
            .ReturnsAsync(Result.Succeeded());
        _tenants.Setup(t => t.Delete(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Callback((Guid id, CancellationToken _) => { _calls.Add("delete tenant"); _tenantRows.Remove(id); }).ReturnsAsync(Result.Succeeded());
        _organizations.Setup(o => o.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => _organizationRows.TryGetValue(id, out var row)
                ? Result<IOrganizationImplementationConfiguration>.Succeeded(row)
                : Result<IOrganizationImplementationConfiguration>.NoValue());
        _organizations.Setup(o => o.Create(It.IsAny<IOrganizationImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((IOrganizationImplementationConfiguration row, string _, string _, string _, CancellationToken _) => { _calls.Add("write organization"); _organizationRows[row.Id] = row; })
            .ReturnsAsync(Result.Succeeded());
        _organizations.Setup(o => o.Delete(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Callback((Guid id, CancellationToken _) => { _calls.Add("delete organization"); _organizationRows.Remove(id); }).ReturnsAsync(Result.Succeeded());
        _records.Setup(r => r.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ConfigurationPage<OrganizationDomainConfiguration>>.Succeeded(
                new ConfigurationPage<OrganizationDomainConfiguration>(0, 1, false, _ => AsyncEnumerable.Empty<OrganizationDomainConfiguration>())));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private OrganizationWriter Organizations(params ICreatedWith<NewOrganization>[] parts) => new(_organizations.Object, _records.Object, _tenants.Object, parts);

    private RecordedCreation<NewOrganization> StartingRoles(bool makes = true) => new(OrganizationParts.StartingRoles, 15, _calls, makes);

    private TenantWriter Tenants(OrganizationWriter organizations, params ICreatedWith<NewTenant>[] parts)
        => new(_tenants.Object, organizations, [new DefaultOrganizationOfTenant(organizations), .. parts]);

    private static NewTenant Beta(string organizationSlug = "main") => new("Beta", "beta", null, null, "Normal", organizationSlug, FromData)
    {
        Administrator = new NewTenantAdministrator(Guid.NewGuid(), "Admin"),
    };

    [Fact]
    public async Task ATenantIsMadeWithItsOrganizationThenTheWorkspaceTheOrganizationNamesThenItsAdministrator()
    {
        var workspace = new RecordedCreation<NewOrganization>(OrganizationParts.DefaultWorkspace, 10, _calls);
        var administrator = new RecordedCreation<NewTenant>(TenantParts.Administrator, 20, _calls);

        var made = await Tenants(Organizations(workspace, StartingRoles()), administrator).Create(Beta(), Token);

        var tenant = made.ShouldHaveSucceeded();
        _calls.ShouldBe(["write tenant", "write organization", "make DefaultWorkspace", "make StartingRoles", "make Administrator"]);
        var organization = _organizationRows.Values.ShouldHaveSingleItem();
        organization.TenantId.ShouldBe(tenant);
        organization.IsDefault.ShouldBeTrue();
        organization.DefaultWorkspaceId.ShouldNotBeNull().ShouldBe(workspace.Request!.DefaultWorkspaceId!.Value);
        workspace.Request.Name.ShouldBe("Beta");
    }

    [Fact]
    public async Task ATenantOnAHostWithoutTheWorkspacesPackageIsRefusedAndNothingIsWritten()
    {
        var made = await Tenants(Organizations(), new RecordedCreation<NewTenant>(TenantParts.Administrator, 20, _calls)).Create(Beta(), Token);

        made.IsFailure.ShouldBeTrue();
        made.CurrentMessage.ShouldNotBeNull().ShouldContain(OrganizationParts.DefaultWorkspace);
        _calls.ShouldBeEmpty();
    }

    // FDW-10579: a tenant made without roles could make no second organization.
    [Fact]
    public async Task ATenantOnAHostThatMakesNoStartingRolesIsRefusedAndNothingIsWritten()
    {
        var made = await Tenants(
            Organizations(new RecordedCreation<NewOrganization>(OrganizationParts.DefaultWorkspace, 10, _calls)),
            new RecordedCreation<NewTenant>(TenantParts.Administrator, 20, _calls)).Create(Beta(), Token);

        made.IsFailure.ShouldBeTrue();
        made.CurrentMessage.ShouldNotBeNull().ShouldContain(OrganizationParts.StartingRoles);
        _calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task StartingRolesThatCannotBeWrittenLeaveNoWorkspaceNoOrganizationAndNoTenant()
    {
        var made = await Tenants(
            Organizations(new RecordedCreation<NewOrganization>(OrganizationParts.DefaultWorkspace, 10, _calls), StartingRoles(makes: false)),
            new RecordedCreation<NewTenant>(TenantParts.Administrator, 20, _calls)).Create(Beta(), Token);

        made.IsFailure.ShouldBeTrue();
        made.CurrentMessage.ShouldBe("StartingRoles failed");
        _calls.ShouldNotContain("make Administrator");
        // The organization undoes itself, then the tenant undoes the organization: a failed part is removed too, and finds nothing left.
        _calls.Skip(4).ShouldBe(["remove StartingRoles", "remove DefaultWorkspace", "delete organization", "remove StartingRoles", "remove DefaultWorkspace", "delete tenant"]);
        _organizationRows.ShouldBeEmpty();
        _tenantRows.Values.ShouldHaveSingleItem().Slug.ShouldBe("global");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task ATenantWhoseOrganizationHasNoSlugIsRefusedAndNothingIsWritten(string slug)
    {
        var made = await Tenants(
            Organizations(new RecordedCreation<NewOrganization>(OrganizationParts.DefaultWorkspace, 10, _calls), StartingRoles()),
            new RecordedCreation<NewTenant>(TenantParts.Administrator, 20, _calls)).Create(Beta(slug), Token);

        made.IsFailure.ShouldBeTrue();
        _calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task AWorkspaceThatCannotBeMadeLeavesNoOrganizationAndNoTenant()
    {
        var made = await Tenants(
            Organizations(new RecordedCreation<NewOrganization>(OrganizationParts.DefaultWorkspace, 10, _calls, makes: false), StartingRoles()),
            new RecordedCreation<NewTenant>(TenantParts.Administrator, 20, _calls)).Create(Beta(), Token);

        made.IsFailure.ShouldBeTrue();
        made.CurrentMessage.ShouldBe("DefaultWorkspace failed");
        _calls.ShouldNotContain("make Administrator");
        _organizationRows.ShouldBeEmpty();
        _tenantRows.Values.ShouldHaveSingleItem().Slug.ShouldBe("global");
    }

    [Fact]
    public async Task AnAdministratorThatCannotBeSetRemovesTheWorkspaceTheDefaultOrganizationAndTheTenantInThatOrder()
    {
        var made = await Tenants(
            Organizations(new RecordedCreation<NewOrganization>(OrganizationParts.DefaultWorkspace, 10, _calls), StartingRoles()),
            new RecordedCreation<NewTenant>(TenantParts.Administrator, 20, _calls, makes: false)).Create(Beta(), Token);

        made.IsFailure.ShouldBeTrue();
        made.CurrentMessage.ShouldBe("Administrator failed");
        _calls.Skip(5).ShouldBe(["remove Administrator", "remove StartingRoles", "remove DefaultWorkspace", "delete organization", "delete tenant"]);
        _organizationRows.ShouldBeEmpty();
    }

    // FDW-8710: a dropped organization creation used to be cancelled part way, its undo with it.
    [Fact]
    public async Task AnOrganizationWhoseRequestIsDroppedAfterItsRowIsWrittenIsFinished()
    {
        using var dropped = new CancellationTokenSource();
        var tenant = _tenantRows.Keys.Single();
        _organizations.Setup(o => o.Create(It.IsAny<IOrganizationImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => dropped.Cancel()).ReturnsAsync(Result.Succeeded());

        var made = await Organizations(new RecordedCreation<NewOrganization>(OrganizationParts.DefaultWorkspace, 10, _calls))
            .Create(new NewOrganization(tenant, "Legal", "legal", FromData), dropped.Token);

        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        _calls.ShouldBe(["make DefaultWorkspace"]);
    }

    [Fact]
    public async Task AnOrganizationAlwaysNamesTheWorkspaceMadeWithIt()
    {
        var workspace = new RecordedCreation<NewOrganization>(OrganizationParts.DefaultWorkspace, 10, _calls);

        var made = await Organizations(workspace).Create(new NewOrganization(_tenantRows.Keys.Single(), "Legal", "legal", new NewOrganizationWorkspace(Guid.NewGuid())), Token);

        var organization = made.ShouldHaveSucceeded();
        _calls.ShouldBe(["write organization", "make DefaultWorkspace"]);
        _organizationRows[organization].DefaultWorkspaceId.ShouldNotBeNull().ShouldBe(workspace.Request!.DefaultWorkspaceId!.Value);
    }

    [Fact]
    public async Task AnOrganizationOnAHostWithoutTheWorkspacesPackageIsRefusedAndNothingIsWritten()
    {
        var made = await Organizations().Create(new NewOrganization(_tenantRows.Keys.Single(), "Legal", "legal", FromData), Token);

        made.IsFailure.ShouldBeTrue();
        made.CurrentMessage.ShouldNotBeNull().ShouldContain(OrganizationParts.DefaultWorkspace);
        _calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task AnOrganizationOfATypeAnotherPackageBringsIsWrittenAsThatType()
    {
        var tenant = _tenantRows.Keys.Single();

        var made = await Organizations(new RecordedCreation<NewOrganization>(OrganizationParts.DefaultWorkspace, 10, _calls)).Create(new NewOrganization(tenant, "North", "north", FromData) { Type = "Branch" }, Token);

        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        _organizations.Verify(o => o.Create(It.IsAny<IOrganizationImplementationConfiguration>(), "Organization", "Branch", "North", It.IsAny<CancellationToken>()), Times.Once);
    }
}
