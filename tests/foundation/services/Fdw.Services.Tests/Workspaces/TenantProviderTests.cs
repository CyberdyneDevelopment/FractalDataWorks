using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy;
using Fdw.Services.Organizations;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Services.Organizations.Configuration;
using Fdw.Services.Tenants;
using Fdw.Services.Tenants.Configuration;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-6528, FDW-9987: the one tenant provider answers tenant facts from the tenant domain, so a run started for a person on the ETL host or the scheduler can be judged.
/// Before it, the null provider failed every lookup and every such run was refused. The membership store here is a small in-memory one that applies the
/// filters a query carries, so a membership that is not current, or one that is deleted, is left out the way the real store leaves it out.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class TenantProviderTests
{
    private static readonly Guid Global = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
    private static readonly Guid Default = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    private static readonly Guid Inactive = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid Missing = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Member = Guid.Parse("66666666-0000-0000-0000-000000000001");
    private static readonly Guid Stranger = Guid.Parse("66666666-0000-0000-0000-000000000002");
    private static readonly Guid GlobalMember = Guid.Parse("66666666-0000-0000-0000-000000000003");

    private readonly List<ITenantImplementationConfiguration> _tenants =
    [
        new GlobalTenantConfiguration { Id = Global, Name = "FDW", Slug = "fdw", Implementation = "Global", IsActive = true },
        new NormalTenantConfiguration { Id = Default, Name = "Default", Slug = "default", Implementation = "Normal", IsActive = true },
        new NormalTenantConfiguration { Id = Inactive, Name = "Old", Slug = "old", Implementation = "Normal", IsActive = false },
    ];

    private readonly List<ITenantImplementationConfiguration> _deleted =
        [new NormalTenantConfiguration { Id = Missing, Name = "Gone", Slug = "gone", Implementation = "Normal" }];

    private readonly List<TenantFeatureRow> _features = [];
    private readonly List<TenantRoleRow> _roles = [];

    private readonly List<UserTenantRow> _memberships =
    [
        new UserTenantRow { UserId = Member, TenantId = Default, IsCurrent = true },
        new UserTenantRow { UserId = GlobalMember, TenantId = Global, IsCurrent = true },
    ];

    private TenantProvider Provider(Result<IConfigurationGateway>? gateway = null)
        => new(Tenants().Object, Gateways(gateway), () => new TenantTables("ConfigurationDb", "tenant", "TenantFeatures", "TenantRoles", "UserTenantsConfiguration"), NullLogger<TenantProvider>.Instance);

    private TenantAccess Access(Result<IConfigurationGateway>? gateway = null)
        => new(Tenants().Object, Mock.Of<IOrganizationConfigurationProvider>(), Gateways(gateway), () => new TenantTables("ConfigurationDb", "tenant", "TenantFeatures", "TenantRoles", "UserTenantsConfiguration"), NullLogger<TenantAccess>.Instance);

    // The store of the memberships, the features and the roles, or the gateway failure stated.
    private IConfigurationGatewayProvider Gateways(Result<IConfigurationGateway>? gateway)
    {
        var store = new Mock<IConfigurationGateway>();
        Holds(store, _memberships);
        Holds(store, _features);
        Holds(store, _roles);
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(gateway ?? Result<IConfigurationGateway>.Succeeded(store.Object));
        return gateways.Object;
    }

    private static void Holds<TRow>(Mock<IConfigurationGateway> store, List<TRow> rows)
        => store.Setup(g => g.Execute<IEnumerable<TRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => Result<IEnumerable<TRow>>.Succeeded(Select(rows, command)));

    // The tenant domain as its provider answers it: a member it does not hold is a success with no value.
    private Mock<ITenantConfigurationProvider> Tenants()
    {
        var tenants = new Mock<ITenantConfigurationProvider>();
        tenants.Setup(t => t.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) =>
            (_tenants.SingleOrDefault(t => t.Id == id) is { } found ? Result<ITenantImplementationConfiguration>.Succeeded(found) : Result<ITenantImplementationConfiguration>.NoValue()));
        tenants.Setup(t => t.Get(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string text, CancellationToken _) =>
            (_tenants.SingleOrDefault(t => t.Name == text || t.Slug == text) is { } found ? Result<ITenantImplementationConfiguration>.Succeeded(found) : Result<ITenantImplementationConfiguration>.NoValue()));
        tenants.Setup(t => t.Get(It.IsAny<CancellationToken>())).ReturnsAsync(() =>
            Result<IReadOnlyList<ITenantImplementationConfiguration>>.Succeeded([.. _tenants]));
        tenants.Setup(t => t.GetDeleted(It.IsAny<CancellationToken>())).ReturnsAsync(() =>
            Result<IReadOnlyList<ITenantImplementationConfiguration>>.Succeeded([.. _deleted]));
        tenants.Setup(t => t.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync((DomainQuery query, CancellationToken _) =>
            Result<ConfigurationPage<TenantDomainConfiguration>>.Succeeded(new ConfigurationPage<TenantDomainConfiguration>(
                query.Skip, query.Take, false,
                _ => _tenants.Select(t => new TenantDomainConfiguration
                {
                    Id = t.Id, Name = t.Name, Slug = t.Slug, Implementation = t.Implementation, IsActive = t.IsActive
                }).ToAsyncEnumerable())));
        return tenants;
    }

    // The rows a query's equality conditions select, the way the store selects them.
    private static List<TRow> Select<TRow>(List<TRow> rows, IDataCommand command)
    {
        var conditions = Conditions(((QueryCommand<TRow>)command).Filter?.Root).ToList();
        return [.. rows.Where(row => conditions.All(c => Equals(typeof(TRow).GetProperty(c.PropertyName)!.GetValue(row), c.Value)))];
    }

    private static IEnumerable<IFilterCondition> Conditions(IFilterNode? node)
    {
        if (node is IFilterCondition condition)
        {
            yield return condition;
        }
        else if (node?.GetType().GetProperty("Nodes")?.GetValue(node) is IEnumerable children)
        {
            foreach (var child in children.OfType<IFilterNode>())
            {
                foreach (var inner in Conditions(child))
                    yield return inner;
            }
        }
    }

    private async Task<bool> MayAct(Guid person, Guid tenant)
    {
        var answer = await Access().ValidateTenantAccess(tenant, person.ToString(), TestContext.Current.CancellationToken);
        answer.IsSuccess.ShouldBeTrue(answer.CurrentMessage);
        return answer.ShouldHaveSucceeded();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ASingleTenantHostRegistersTheTenantProviderAndTheTenantAccess()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Services.AddSingleton(Mock.Of<IConfigurationGatewayProvider>());
        builder.Services.AddLogging();

        new SingleTenantMultitenancyType().Register(builder, NullLoggerFactory.Instance).IsSuccess.ShouldBeTrue();
        TenantTypes.Register(builder, NullLoggerFactory.Instance, force: true).IsSuccess.ShouldBeTrue();
        OrganizationTypes.Register(builder, NullLoggerFactory.Instance, force: true).IsSuccess.ShouldBeTrue();

        using var provider = builder.Services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantProvider>().ShouldBeOfType<TenantProvider>();
        scope.ServiceProvider.GetRequiredService<ITenantAccess>().ShouldBeOfType<TenantAccess>();
        await Task.CompletedTask;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AMemberMayActInTheirTenant() => (await MayAct(Member, Default)).ShouldBeTrue();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonWhoIsNotAMemberMayNotAct() => (await MayAct(Stranger, Default)).ShouldBeFalse();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AMemberOfTheGlobalTenantMayActInAnyActiveTenant() => (await MayAct(GlobalMember, Default)).ShouldBeTrue();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AMembershipRemovedAfterARunWasQueuedIsRefusedWhenTheRunIsJudged()
    {
        (await MayAct(Member, Default)).ShouldBeTrue();

        _memberships.Single(m => m.UserId == Member).IsCurrent = false;

        (await MayAct(Member, Default)).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADeletedTenantIsAnsweredOnlyByTheListOfDeletedTenants()
    {
        var deleted = await Provider().GetDeleted(TestContext.Current.CancellationToken);
        var all = await Provider().Get(TestContext.Current.CancellationToken);

        deleted.ShouldHaveSucceeded().ShouldNotBeNull().ShouldHaveSingleItem().Slug.ShouldBe("gone");
        all.ShouldHaveSucceeded().ShouldNotBeNull().ShouldNotContain(tenant => tenant.Slug == "gone");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ADeletedMembershipIsNotAMembership()
    {
        _memberships.Single(m => m.UserId == Member).IsDeleted = true;

        (await MayAct(Member, Default)).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task NobodyMayActInAnInactiveTenant()
    {
        _memberships.Add(new UserTenantRow { UserId = Member, TenantId = Inactive, IsCurrent = true });

        (await MayAct(Member, Inactive)).ShouldBeFalse();
        (await MayAct(GlobalMember, Inactive)).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATenantWithNoRowIsNotActedInEvenByAGlobalMember() => (await MayAct(GlobalMember, Missing)).ShouldBeFalse();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATenantTheDomainNoLongerHoldsIsNotActedIn()
    {
        _tenants.RemoveAll(t => t.Id == Default);

        (await MayAct(Member, Default)).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ThePersonMustBeAnIdAndSaysSoWithItsOwnCode()
    {
        var answer = await Access().ValidateTenantAccess(Default, "not-an-id", TestContext.Current.CancellationToken);

        answer.IsFailure.ShouldBeTrue();
        answer.Messages[^1].Code.ShouldBe("TENANTLOOKUP-30003");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStoreThatCannotBeReachedIsADependencyFailureAndNeverAnAnswerOfNo()
    {
        var access = Access(Failure.From(new Fdw.Messages.GenericMessage("the store is down")));

        var answer = await access.ValidateTenantAccess(Default, Member.ToString(), TestContext.Current.CancellationToken);

        answer.IsFailure.ShouldBeTrue();
        answer.Messages[^1].Code.ShouldBe("TENANTLOOKUP-60001");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheGlobalTenantIsKnownAsGlobalAndAnOrdinaryOneIsNot()
    {
        var provider = Provider();

        (await provider.Get(Global, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().IsGlobal.ShouldBeTrue();
        (await provider.Get(Default, TestContext.Current.CancellationToken)).ShouldHaveSucceeded().IsGlobal.ShouldBeFalse();
        (await provider.Get("default", TestContext.Current.CancellationToken)).ShouldHaveSucceeded().Id.ShouldBe(Default);
        (await provider.Get(TestContext.Current.CancellationToken)).ShouldHaveSucceeded().Select(t => t.Id).ShouldBe([Global, Default, Inactive], ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATenantTheStoreDoesNotHoldIsNotFoundWithItsOwnCode()
    {
        var answer = await Provider().Get(Missing, TestContext.Current.CancellationToken);

        answer.IsFailure.ShouldBeTrue();
        answer.Messages[^1].Code.ShouldBe("TENANTLOOKUP-30001");
        FailureCategory.IsMissing(answer).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AQuestionTheOptionDoesNotAnswerSaysSoAndNeverAnswersYes()
    {
        var answer = await Access().ValidateOrganizationAccess(Default, Guid.NewGuid(), Member.ToString(), TestContext.Current.CancellationToken);

        answer.IsFailure.ShouldBeTrue();
        answer.Messages[^1].Code.ShouldBe("TENANTLOOKUP-60002");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ThisProvidersAnswerIsTheSharedRulesAnswerOverTheSameRows()
    {
        // One rule, asked by every provider that answers from rows: this provider's answer for every person and tenant is the rule's own answer over the same rows.
        var facts = _tenants.Select(t => new TenantFact(t.Id, t.IsActive, t.Id == Global)).ToList();
        foreach (var person in new[] { Member, Stranger, GlobalMember })
        {
            var memberOf = _memberships.Where(m => m.UserId == person).Select(m => m.TenantId).ToHashSet();
            foreach (var tenant in new[] { Global, Default, Inactive, Missing })
                (await MayAct(person, tenant)).ShouldBe(TenantAccessRule.Allows(tenant, facts, memberOf), $"{person} in {tenant}");
        }
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ASingleTenantHostWhoseSchemaLacksTheTenantContainersDoesNotStartAndNamesEachOne()
    {
        var host = new HostApplicationBuilder();
        host.Services.AddSingleton(new Fdw.Services.Data.Configuration.ConfigurationSchema());
        using var app = host.Build();

        var result = new SingleTenantMultitenancyType().Initialize(app, NullLoggerFactory.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Messages.Select(m => m.Code).ShouldBe(Enumerable.Repeat("TENANTLOOKUP-60003", 9));
        foreach (var container in new[]
        {
            "Tenants", "GlobalTenantConfiguration", "NormalTenantConfiguration", "SystemTenantConfiguration",
            "TenantFeatures", "TenantRoles", "UserTenantsConfiguration", "Organization", "OrganizationConfiguration"
        })
            result.Messages.Select(m => m.Message).ShouldContain(m => m.Contains($"'{container}'", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATenantWhoseImplementationThisHostDoesNotHaveFailsEveryAnswerAndIsNeverGuessed()
    {
        _tenants.Add(new NormalTenantConfiguration { Id = Missing, Name = "Odd", Slug = "odd", Implementation = "Unheard", IsActive = true });
        var provider = Provider();

        (await provider.Get(Missing, TestContext.Current.CancellationToken)).Messages[^1].Code.ShouldBe("TENANTLOOKUP-60004");
        (await Access().ValidateTenantAccess(Default, Member.ToString(), TestContext.Current.CancellationToken)).Messages[^1].Code.ShouldBe("TENANTLOOKUP-60004");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Functional")]
    public async Task EachTenantHoldsItsOwnFeaturesAndRoles()
    {
        _features.Add(new TenantFeatureRow { TenantId = Default, Feature = "reports" });
        _features.Add(new TenantFeatureRow { TenantId = Global, Feature = "admin" });
        _roles.Add(new TenantRoleRow { TenantId = Default, Role = "Analyst" });

        var tenants = (await Provider().Get(TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ToDictionary(t => t.Id);

        tenants[Default].Options.HasFeature("reports").ShouldBeTrue();
        tenants[Default].Options.HasFeature("admin").ShouldBeFalse();
        tenants[Default].AvailableRoles.ShouldBe(["Analyst"]);
        tenants[Global].Options.HasFeature("admin").ShouldBeTrue();
        tenants[Inactive].AvailableRoles.ShouldBeEmpty();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData(true, true, 1, true)]
    [InlineData(true, true, 0, false)]
    [InlineData(false, true, 1, false)]
    [InlineData(true, false, 1, false)]
    public async Task APersonActsInAnActiveOrganizationOfTheTenantOnlyWithAccessRows(bool ofTheTenant, bool active, int rows, bool expected)
    {
        var organization = Guid.Parse("44444444-0000-0000-0000-000000000001");
        var organizations = new Mock<IOrganizationConfigurationProvider>();
        organizations.Setup(o => o.Get(organization, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IOrganizationImplementationConfiguration>.Succeeded(
            new OrganizationImplementationConfiguration { Id = organization, TenantId = ofTheTenant ? Default : Global, IsActive = active }));
        var access = new Mock<IOrgAccessProvider>();
        access.Setup(a => a.Get(Member, Default, organization, It.IsAny<CancellationToken>())).ReturnsAsync(
            Result<IReadOnlyList<TenantOrgAccessConfiguration>>.Succeeded([.. Enumerable.Range(0, rows).Select(_ => new TenantOrgAccessConfiguration())]));
        var tenantAccess = new TenantAccess(
            Tenants().Object, organizations.Object, Mock.Of<IConfigurationGatewayProvider>(), () => new TenantTables("ConfigurationDb", "tenant", "TenantFeatures", "TenantRoles", "UserTenantsConfiguration"), NullLogger<TenantAccess>.Instance, access.Object);

        var may = await tenantAccess.ValidateOrganizationAccess(Default, organization, Member.ToString(), TestContext.Current.CancellationToken);

        may.HasSucceeded(out var mayValue).ShouldBeTrue(may.CurrentMessage);
        mayValue.ShouldBe(expected);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnOrganizationThatIsNotThereIsNotFoundAndNoAccessIsRead()
    {
        var organizations = new Mock<IOrganizationConfigurationProvider>();
        organizations.Setup(o => o.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<IOrganizationImplementationConfiguration>.NoValue());
        var tenantAccess = new TenantAccess(
            Tenants().Object, organizations.Object, Mock.Of<IConfigurationGatewayProvider>(), () => new TenantTables("ConfigurationDb", "tenant", "TenantFeatures", "TenantRoles", "UserTenantsConfiguration"), NullLogger<TenantAccess>.Instance,
            new Mock<IOrgAccessProvider>(MockBehavior.Strict).Object);

        var may = await tenantAccess.ValidateOrganizationAccess(Default, Guid.NewGuid(), Member.ToString(), TestContext.Current.CancellationToken);

        may.IsFailure.ShouldBeTrue();
        may.Messages[^1].Code.ShouldBe("ORGLOOKUP-30001");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task ATenantWhoseFeaturesOrRolesCannotBeReadIsAFailureAndNeverAPartialTenant(bool featuresFail, bool list)
    {
        var store = new Mock<IConfigurationGateway>();
        Holds(store, _features);
        Holds(store, _roles);
        if (featuresFail) Fails<TenantFeatureRow>(store); else Fails<TenantRoleRow>(store);
        var provider = Provider(Result<IConfigurationGateway>.Succeeded(store.Object));

        Result answer = list
            ? (await provider.Get(TestContext.Current.CancellationToken)).PassUp()
            : (await provider.Get(Default, TestContext.Current.CancellationToken)).PassUp();

        answer.IsFailure.ShouldBeTrue();
        answer.Messages[^1].Code.ShouldBe("TENANTLOOKUP-90003");
    }

    private static void Fails<TRow>(Mock<IConfigurationGateway> store)
        => store.Setup(g => g.Execute<IEnumerable<TRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("the read failed")));
}
