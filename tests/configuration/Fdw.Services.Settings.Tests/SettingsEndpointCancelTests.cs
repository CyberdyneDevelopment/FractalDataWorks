using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Endpoints;
using Fdw.Tests;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Settings.Tests;

/// <summary>
/// FDW-6830: the setting endpoints answer a cancel as the HTTP cancel (499). A cancelled read of the role or tenant settings is neither a
/// "no such setting" (the update endpoints used to read a failed read as an empty list) nor a plain failure. A home page change that was
/// written is audited to the end whatever the caller's token says, and answered as done (FDW-7895).
/// </summary>
public sealed class SettingsEndpointCancelTests
{
    private const int CancelledStatus = 499;

    private static readonly Guid Tenant = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Finance = new("44444444-0000-0000-0000-000000000001");

    private static Result Cancelled() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    // ----- Role settings -----

    private sealed class CreateRole(IRoleSettingConfigurationProvider provider)
        : CreateRoleSettingEndpointBase(NullLogger<CreateRoleSettingEndpointBase>.Instance, provider)
    {
    }

    private sealed class UpdateRole(IRoleSettingConfigurationProvider provider)
        : UpdateRoleSettingEndpointBase(NullLogger<UpdateRoleSettingEndpointBase>.Instance, provider)
    {
    }

    private static Mock<IRoleSettingConfigurationProvider> CancelledRoleSettings()
    {
        var provider = new Mock<IRoleSettingConfigurationProvider>(MockBehavior.Strict);
        provider.HoldsRows(() => Cancelled<IReadOnlyList<IRoleSettingImplementationConfiguration>>());
        return provider;
    }

    [Fact]
    public async Task CreatingARoleSettingWhoseExistenceReadWasCancelledAnswersCancelled()
    {
        var endpoint = Factory.Create<CreateRole>(CancelledRoleSettings().Object);

        await endpoint.HandleAsync(
            new CreateRoleSettingRequest { TenantId = Tenant, RoleName = "Analyst", SettingName = "PageSize", SettingValue = "50" },
            CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    [Fact]
    public async Task UpdatingARoleSettingWhoseReadWasCancelledAnswersCancelledNotNotFound()
    {
        var endpoint = Factory.Create<UpdateRole>(CancelledRoleSettings().Object);

        await endpoint.HandleAsync(
            new UpdateRoleSettingRequest { TenantId = Tenant, RoleName = "Analyst", SettingName = "PageSize", SettingValue = "60" },
            CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    [Fact]
    public async Task UpdatingARoleSettingWhoseSecondReadWasCancelledAnswersCancelled()
    {
        var found = new RoleSettingImplementationConfiguration
        {
            Id = Guid.NewGuid(), Name = "role-setting", TenantId = Tenant, RoleName = "Analyst", SettingName = "PageSize", SettingValue = "50", IsActive = true,
        };
        var provider = new Mock<IRoleSettingConfigurationProvider>(MockBehavior.Strict);
        // The first read asks twice: for the record and for its value row.
        var asked = 0;
        provider.HoldsRows(() => ++asked <= 2
            ? Result<IReadOnlyList<IRoleSettingImplementationConfiguration>>.Succeeded([found])
            : Cancelled<IReadOnlyList<IRoleSettingImplementationConfiguration>>());
        var endpoint = Factory.Create<UpdateRole>(provider.Object);

        await endpoint.HandleAsync(
            new UpdateRoleSettingRequest { TenantId = Tenant, RoleName = "Analyst", SettingName = "PageSize", SettingValue = "60" },
            CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
        asked.ShouldBe(3);
    }

    // ----- Tenant settings -----

    private sealed class CreateTenant(ITenantSettingConfigurationProvider provider)
        : CreateTenantSettingEndpointBase(NullLogger<CreateTenantSettingEndpointBase>.Instance, provider)
    {
    }

    private sealed class UpdateTenant(ITenantSettingConfigurationProvider provider)
        : UpdateTenantSettingEndpointBase(NullLogger<UpdateTenantSettingEndpointBase>.Instance, provider)
    {
    }

    private static Mock<ITenantSettingConfigurationProvider> CancelledTenantSettings()
    {
        var provider = new Mock<ITenantSettingConfigurationProvider>(MockBehavior.Strict);
        provider.HoldsRows(() => Cancelled<IReadOnlyList<ITenantSettingImplementationConfiguration>>());
        return provider;
    }

    [Fact]
    public async Task CreatingATenantSettingWhoseExistenceReadWasCancelledAnswersCancelled()
    {
        var endpoint = Factory.Create<CreateTenant>(CancelledTenantSettings().Object);

        await endpoint.HandleAsync(
            new CreateTenantSettingRequest { TenantId = Tenant, SettingName = "PageSize", SettingValue = "50" },
            CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    [Fact]
    public async Task UpdatingATenantSettingWhoseReadWasCancelledAnswersCancelledNotNotFound()
    {
        var endpoint = Factory.Create<UpdateTenant>(CancelledTenantSettings().Object);

        await endpoint.HandleAsync(
            new UpdateTenantSettingRequest { TenantId = Tenant, SettingName = "PageSize", SettingValue = "60" },
            CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    [Fact]
    public async Task UpdatingATenantSettingWhoseSecondReadWasCancelledAnswersCancelled()
    {
        var found = new TenantSettingImplementationConfiguration
        {
            Id = Guid.NewGuid(), Name = "tenant-setting", TenantId = Tenant, SettingName = "PageSize", SettingValue = "50", IsActive = true,
        };
        var provider = new Mock<ITenantSettingConfigurationProvider>(MockBehavior.Strict);
        // The first read asks twice: for the record and for its value row.
        var asked = 0;
        provider.HoldsRows(() => ++asked <= 2
            ? Result<IReadOnlyList<ITenantSettingImplementationConfiguration>>.Succeeded([found])
            : Cancelled<IReadOnlyList<ITenantSettingImplementationConfiguration>>());
        var endpoint = Factory.Create<UpdateTenant>(provider.Object);

        await endpoint.HandleAsync(
            new UpdateTenantSettingRequest { TenantId = Tenant, SettingName = "PageSize", SettingValue = "60" },
            CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
        asked.ShouldBe(3);
    }

    // ----- Home page change (HomePageChange.Recorded) -----

    private sealed class SaveOrganizationPage(IHomePages pages, IOrganizationScope organizations, IAdministrativeAudit audit)
        : SaveOrganizationHomePageDraftEndpointBase(pages, organizations, audit, NullLogger<SaveOrganizationHomePageDraftEndpointBase>.Instance)
    {
        protected override void ConfigureEndpoint() => AllowAnonymous();
    }

    private sealed class PublishOrganizationPage(IHomePages pages, IOrganizationScope organizations, IAdministrativeAudit audit)
        : PublishOrganizationHomePageEndpointBase(pages, organizations, audit, NullLogger<PublishOrganizationHomePageEndpointBase>.Instance)
    {
        protected override void ConfigureEndpoint() => AllowAnonymous();
    }

    private static Mock<IOrganizationScope> WritableOrganization()
    {
        var organizations = new Mock<IOrganizationScope>(MockBehavior.Strict);
        organizations.Setup(o => o.TenantOf("home-page:write", Finance, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Tenant));
        return organizations;
    }

    // The caller's token is cancelled while the record is written: the audit answers a cancel on it, and records on CancellationToken.None.
    private static Mock<IAdministrativeAudit> AuditCancelledOnTheCallersToken()
    {
        var audit = new Mock<IAdministrativeAudit>(MockBehavior.Strict);
        audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.Is<CancellationToken>(t => t.CanBeCanceled))).ReturnsAsync(Cancelled());
        audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.Is<CancellationToken>(t => !t.CanBeCanceled))).ReturnsAsync(Result.Succeeded());
        return audit;
    }

    private static Mock<IHomePages> PagesThatHold()
    {
        var pages = new Mock<IHomePages>(MockBehavior.Strict);
        pages.Setup(p => p.Get(It.IsAny<HomePageScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<HomePageSet>.Succeeded(new HomePageSet(null, """{"version":1,"cards":[]}""")));
        return pages;
    }

    [Fact]
    public async Task SavingAHomePageDraftWhoseAuditTheCallerCancelsStillRecordsItAndAnswersTheChange()
    {
        var pages = PagesThatHold();
        pages.Setup(p => p.SaveDraft(It.IsAny<HomePageScope>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var audit = AuditCancelledOnTheCallersToken();
        var endpoint = Factory.Create<SaveOrganizationPage>(pages.Object, WritableOrganization().Object, audit.Object);
        using var document = JsonDocument.Parse("""{"version":1,"cards":[]}""");
        using var caller = new CancellationTokenSource();

        await endpoint.HandleAsync(new SaveOrganizationHomePageDraftRequest { OrganizationId = Finance, Page = document.RootElement }, caller.Token);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        audit.Verify(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.Is<CancellationToken>(t => !t.CanBeCanceled)), Times.Once);
    }

    [Fact]
    public async Task PublishingAHomePageWhoseAuditTheCallerCancelsStillRecordsItAndAnswersTheChange()
    {
        var pages = PagesThatHold();
        pages.Setup(p => p.Publish(It.IsAny<HomePageScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var audit = AuditCancelledOnTheCallersToken();
        var endpoint = Factory.Create<PublishOrganizationPage>(pages.Object, WritableOrganization().Object, audit.Object);
        using var caller = new CancellationTokenSource();

        await endpoint.HandleAsync(new OrganizationHomePageRequest { OrganizationId = Finance }, caller.Token);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        audit.Verify(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.Is<CancellationToken>(t => !t.CanBeCanceled)), Times.Once);
    }

    [Fact]
    public async Task PublishingAHomePageWhoseAuditFailsAnswersTheAuditsOwnFailure()
    {
        var pages = PagesThatHold();
        pages.Setup(p => p.Publish(It.IsAny<HomePageScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var audit = new Mock<IAdministrativeAudit>(MockBehavior.Strict);
        audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.IsAny<CancellationToken>())).ReturnsAsync(Failure.From(UnstatedFailure.Message()));
        var endpoint = Factory.Create<PublishOrganizationPage>(pages.Object, WritableOrganization().Object, audit.Object);

        await endpoint.HandleAsync(new OrganizationHomePageRequest { OrganizationId = Finance }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(500);
    }
}
