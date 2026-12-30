using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Apps.Tests;

/// <summary>
/// Which apps a tenant, an organization and a person have: what is switched on for the tenant, without what was taken away for the organization (FDW-9996, FDW-9997).
/// </summary>
public sealed class AppAccessProviderTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid Finance = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly AppImplementationConfiguration Portal = App("Portal", "data-portal");
    private static readonly AppImplementationConfiguration Audit = App("Audit", "audit");

    private readonly Mock<IConfigurationGateway> _gateway = new();
    private readonly List<(string Right, ThingScope Scope)> _asked = [];
    private readonly List<Guid> _removed = [];
    private readonly Mock<IAuthenticationContext> _person = new();

    private static AppImplementationConfiguration App(string name, string slug)
        => new() { Id = Guid.CreateVersion7(), Name = name, Slug = slug, DisplayName = $"The {name}", Domain = "App", Implementation = "DataPortal" };

    private AppAccessProvider Access(bool allowed, params Guid[] held)
    {
        _gateway.Setup(g => g.Execute<IEnumerable<TenantAppRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<TenantAppRow>>.Succeeded([.. held.Select(app => new TenantAppRow { Id = Guid.CreateVersion7(), TenantId = Tenant, AppId = app })]));
        _gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.Succeeded(1));
        _gateway.Setup(g => g.Execute<IEnumerable<OrganizationAppRemovalRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IEnumerable<OrganizationAppRemovalRow>>.Succeeded(
                [.. _removed.Select(app => new OrganizationAppRemovalRow { Id = Guid.CreateVersion7(), TenantId = Tenant, OrganizationId = Finance, AppId = app })]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get("PlatformConfiguration")).Returns(Result<IConfigurationGateway>.Succeeded(_gateway.Object));

        var apps = new Mock<IAppConfigurationProvider>();
        apps.Setup(a => a.Get(It.IsAny<CancellationToken>())).ReturnsAsync(Result<IReadOnlyList<IAppImplementationConfiguration>>.Succeeded([Portal, Audit]));
        apps.Setup(a => a.Get(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<IAppImplementationConfiguration>.NoValue());
        apps.Setup(a => a.Get("Portal", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IAppImplementationConfiguration>.Succeeded(Portal));

        var authority = new Mock<IScopeAuthority>();
        authority.Setup(a => a.May(It.IsAny<string>(), It.IsAny<ThingScope>(), It.IsAny<CancellationToken>()))
            .Callback((string right, ThingScope scope, CancellationToken _) => _asked.Add((right, scope)))
            .ReturnsAsync(allowed ? Result.Succeeded() : Failure.From(new GenericMessage("the caller holds no such right")));
        var organizations = new Mock<IOrganizationScope>();
        organizations.Setup(o => o.TenantOf(It.IsAny<string>(), Finance, It.IsAny<CancellationToken>()))
            .Callback((string right, Guid organization, CancellationToken _) => _asked.Add((right, new ThingScope(Tenant, organization))))
            .ReturnsAsync(allowed ? Result<Guid>.Succeeded(Tenant) : Failure.From(new GenericMessage("the caller holds no such right")));
        var caller = new Mock<IAuthenticationContextAccessor>();
        caller.Setup(c => c.Current).Returns(_person.Object);
        return new AppAccessProvider(
            apps.Object, gateways.Object, new AppAccessTables("PlatformConfiguration", "app", "TenantApp", "OrganizationAppRemoval"), authority.Object, organizations.Object,
            caller.Object, NullLogger<AppAccessProvider>.Instance);
    }

    private void Writes(int times)
        => _gateway.Verify(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()), Times.Exactly(times));

    [Fact]
    [Trait("Priority", "P0")]
    public async Task EveryAppIsListedInOrderAndOnlyTheOnesTheTenantHasAreOn()
    {
        var listed = await Access(true, Portal.Id).ForTenant(Tenant, TestContext.Current.CancellationToken);

        listed.IsSuccess.ShouldBeTrue();
        listed.ShouldHaveSucceeded().Select(app => (app.Slug, app.Enabled)).ShouldBe([("audit", false), ("data-portal", true)]);
        _asked.ShouldBe([("tenants:read", new ThingScope(Tenant, null))]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task TheRowOfADeletedAppListsNothing()
    {
        var listed = await Access(true, Guid.CreateVersion7()).ForTenant(Tenant, TestContext.Current.CancellationToken);

        listed.ShouldHaveSucceeded().Count.ShouldBe(2);
        listed.ShouldHaveSucceeded().ShouldAllBe(app => !app.Enabled);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task SwitchingAnAppWritesOnce(bool enabled, bool had)
    {
        var set = await Access(true, had ? [Portal.Id] : []).SetForTenant(Tenant, "Portal", enabled, TestContext.Current.CancellationToken);

        set.IsSuccess.ShouldBeTrue();
        set.ShouldHaveSucceeded().Enabled.ShouldBe(enabled);
        set.ShouldHaveSucceeded().Id.ShouldBe(Portal.Id);
        Writes(1);
        _asked.ShouldBe([("tenants:write", new ThingScope(Tenant, null))]);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SwitchingAnAppToTheStateItIsInWritesNothing(bool enabled)
    {
        var set = await Access(true, enabled ? [Portal.Id] : []).SetForTenant(Tenant, "Portal", enabled, TestContext.Current.CancellationToken);

        set.IsSuccess.ShouldBeTrue();
        Writes(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnAppThereIsNotIsNotFound()
    {
        var set = await Access(true).SetForTenant(Tenant, "Payroll", true, TestContext.Current.CancellationToken);

        set.IsFailure.ShouldBeTrue();
        set.Messages.ShouldContain(message => message.Message.Contains("There is no app 'Payroll'", StringComparison.Ordinal));
        Writes(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallerWithoutTheRightReadsAndChangesNothing()
    {
        var access = Access(false, Portal.Id);

        (await access.ForTenant(Tenant, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await access.SetForTenant(Tenant, "Portal", false, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await access.ForOrganization(Finance, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await access.SetForOrganization(Finance, "Portal", false, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

        _gateway.VerifyNoOtherCalls();
    }

    private void SignedIn(Guid? organization)
    {
        _person.Setup(p => p.IsAuthenticated).Returns(true);
        _person.Setup(p => p.ActiveTenantId).Returns(Tenant);
        _person.Setup(p => p.ActiveOrgId).Returns(organization);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOrganizationThatTookNothingAwayHasEveryAppOfItsTenantAndNoOther()
    {
        var listed = await Access(true, Portal.Id).ForOrganization(Finance, TestContext.Current.CancellationToken);

        listed.ShouldHaveSucceeded().Select(app => (app.Slug, app.Enabled)).ShouldBe([("data-portal", true)]);
        _asked.ShouldBe([("organizations:read", new ThingScope(Tenant, Finance))]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOrganizationThatTookOneAwayHasTheRest()
    {
        _removed.Add(Portal.Id);

        var listed = await Access(true, Portal.Id, Audit.Id).ForOrganization(Finance, TestContext.Current.CancellationToken);

        listed.ShouldHaveSucceeded().Select(app => (app.Slug, app.Enabled)).ShouldBe([("audit", true), ("data-portal", false)]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnOrganizationIsRefusedAnAppItsTenantLacks()
    {
        var set = await Access(true, Audit.Id).SetForOrganization(Finance, "Portal", true, TestContext.Current.CancellationToken);

        set.IsFailure.ShouldBeTrue();
        set.Messages.ShouldContain(message => message.Message.Contains("does not have the app", StringComparison.Ordinal));
        Writes(0);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(true, true, 1)]
    [InlineData(false, false, 1)]
    [InlineData(true, false, 0)]
    [InlineData(false, true, 0)]
    public async Task SwitchingAnAppForAnOrganizationWritesOnlyAChange(bool enabled, bool tookAway, int writes)
    {
        if (tookAway)
            _removed.Add(Portal.Id);

        var set = await Access(true, Portal.Id).SetForOrganization(Finance, "Portal", enabled, TestContext.Current.CancellationToken);

        set.IsSuccess.ShouldBeTrue();
        set.ShouldHaveSucceeded().Enabled.ShouldBe(enabled);
        Writes(writes);
        _asked.ShouldBe([("organizations:write", new ThingScope(Tenant, Finance))]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APersonHasTheAppsOfTheirTenantWithoutWhatTheirOrganizationTookAway()
    {
        _removed.Add(Portal.Id);
        SignedIn(Finance);

        var listed = await Access(true, Portal.Id, Audit.Id).ForCaller(TestContext.Current.CancellationToken);

        listed.ShouldHaveSucceeded().Select(app => app.Slug).ShouldBe(["audit"]);
        _asked.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APersonInNoOrganizationHasEveryAppOfTheirTenant()
    {
        _removed.Add(Portal.Id);
        SignedIn(null);

        var listed = await Access(true, Portal.Id, Audit.Id).ForCaller(TestContext.Current.CancellationToken);

        listed.ShouldHaveSucceeded().Select(app => app.Slug).ShouldBe(["audit", "data-portal"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APersonWhoseTenantHasNoAppGetsAnEmptyList()
    {
        SignedIn(null);

        var listed = await Access(true).ForCaller(TestContext.Current.CancellationToken);

        listed.IsSuccess.ShouldBeTrue();
        listed.ShouldHaveSucceeded().ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task NobodySignedInIsRefused()
    {
        (await Access(true, Portal.Id).ForCaller(TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();

        _gateway.VerifyNoOtherCalls();
    }
}
