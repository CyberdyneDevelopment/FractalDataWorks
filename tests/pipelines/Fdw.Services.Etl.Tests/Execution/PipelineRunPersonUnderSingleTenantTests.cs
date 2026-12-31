using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Steps;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Multitenancy;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Tenants;
using Fdw.Services.Tenants.Configuration;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// FDW-6528: a run started for a person is judged with the tenant provider the reference ETL host and the scheduler really register (the SingleTenant option's), and the
/// real account eligibility. Every earlier test of the judge stood in a tenant provider that answers yes, so none could see that the host's own provider failed every lookup
/// and refused every run for a person.
/// </summary>
[Collection(EtlOperationalConnectionCollection.Name)]
public sealed class PipelineRunPersonUnderSingleTenantTests
{
    private static readonly Guid Tenant = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    private static readonly Guid GlobalTenant = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
    private static readonly Guid Member = Guid.Parse("66666666-0000-0000-0000-000000000001");
    private static readonly Guid Stranger = Guid.Parse("66666666-0000-0000-0000-000000000002");
    private static readonly Guid GlobalMember = Guid.Parse("66666666-0000-0000-0000-000000000003");

    private readonly List<TenantDomainConfiguration> _tenants =
    [
        new TenantDomainConfiguration { Id = GlobalTenant, Name = "FDW", Slug = "fdw", Implementation = "Global", IsActive = true },
        new TenantDomainConfiguration { Id = Tenant, Name = "Default", Slug = "default", Implementation = "Normal", IsActive = true },
    ];

    private readonly List<UserTenantRow> _memberships =
    [
        new UserTenantRow { UserId = Member, TenantId = Tenant, IsCurrent = true },
        new UserTenantRow { UserId = GlobalMember, TenantId = GlobalTenant, IsCurrent = true },
    ];

    // What each person holds in each tenant. A person who is not named holds what the run's roles carry in the tenant and in the global tenant.
    private readonly Dictionary<(Guid Person, Guid Tenant), string[]> _held = [];

    private readonly List<(bool IsSystem, Guid Tenant)> _permissionReads = [];
    private readonly AuthenticationContextAccessor _accessor = new();

    // The services a host that runs person runs resolves: the SingleTenant option's tenant provider over an in-memory store, and the real account eligibility.
    private ServiceProvider Services()
    {
        var store = new Mock<IConfigurationGateway>();
        store.Setup(g => g.Execute<IEnumerable<UserTenantRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand command, DataStoreTarget _, CancellationToken _) => Result<IEnumerable<UserTenantRow>>.Succeeded(Select(_memberships, command)));
        store.Setup(g => g.Execute<IEnumerable<TenantFeatureRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<TenantFeatureRow>>.Succeeded([]));
        store.Setup(g => g.Execute<IEnumerable<TenantRoleRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<TenantRoleRow>>.Succeeded([]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(store.Object));

        var users = new Mock<IUserConfigurationProvider>();
        users.Setup(u => u.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) =>
            Result<IUserImplementationConfiguration>.Succeeded(new UserImplementationConfiguration { Id = id, TenantId = Tenant, IsActive = true }));

        var roles = new Mock<IRoleGrants>();
        roles.Setup(r => r.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyCollection<string>>.Succeeded(["datasets:read", "datastores:write"]));
        var services = new ServiceCollection();
        var permissions = new Mock<IUserPermissions>();
        permissions.Setup(p => p.Get(It.IsAny<string>(), It.IsAny<Guid?>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string person, Guid? tenant, Guid? _, CancellationToken _) =>
            {
                _permissionReads.Add((_accessor.Current is { IsSystemContext: true }, tenant!.Value));
                var held = _held.TryGetValue((Guid.Parse(person), tenant.Value), out var stated) ? stated : ["datasets:read", "datastores:write"];
                return Result<EffectiveAuthorization>.Succeeded(new EffectiveAuthorization(held, held.Length == 0 ? [] : ["Analyst"], null));
            });
        services.AddSingleton<IAuthenticationContextAccessor>(_accessor);

        services.AddSingleton(roles.Object);
        services.AddSingleton(permissions.Object);
        services.AddSingleton<IIssuanceEligibility>(new UserAccountEligibility(users.Object, new AuthenticationContextAccessor()));
        var tenants = new Mock<ITenantConfigurationProvider>();
        tenants.Setup(t => t.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) =>
            (_tenants.Where(t => t.Id == id).Select(Record).SingleOrDefault() is { } found ? Result<ITenantImplementationConfiguration>.Succeeded(found) : Result<ITenantImplementationConfiguration>.NoValue()));
        tenants.Setup(t => t.Get(It.IsAny<CancellationToken>())).ReturnsAsync(() =>
            Result<IReadOnlyList<ITenantImplementationConfiguration>>.Succeeded([.. _tenants.Select(Record)]));
        tenants.Setup(t => t.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync((DomainQuery query, CancellationToken _) =>
            Result<ConfigurationPage<TenantDomainConfiguration>>.Succeeded(
                new ConfigurationPage<TenantDomainConfiguration>(query.Skip, query.Take, false, _ => _tenants.ToAsyncEnumerable())));
        services.AddSingleton<ITenantProvider>(new TenantProvider(
            tenants.Object, gateways.Object, () => new TenantTables("PlatformConfiguration", "tenant", "TenantFeatures", "TenantRoles", "UserTenantsConfiguration"),
            NullLogger<TenantProvider>.Instance));
        services.AddSingleton<ITenantAccess>(new TenantAccess(
            tenants.Object, Mock.Of<IOrganizationConfigurationProvider>(), gateways.Object,
            () => new TenantTables("PlatformConfiguration", "tenant", "TenantFeatures", "TenantRoles", "UserTenantsConfiguration"), NullLogger<TenantAccess>.Instance));
        return services.BuildServiceProvider();
    }

    // The whole record of a tenant, as its domain provider answers it: the implementation the domain row holds.
    private static ITenantImplementationConfiguration Record(TenantDomainConfiguration row)
    {
        ITenantImplementationConfiguration record = row.Id == GlobalTenant ? new GlobalTenantConfiguration() : new NormalTenantConfiguration();
        record.Id = row.Id;
        record.Name = row.Name;
        record.Slug = row.Slug;
        record.Implementation = row.Implementation!;
        record.IsActive = row.IsActive;
        return record;
    }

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

    private static PipelineExecutionRequest Request(Guid person, Guid? tenant = null) => new()
    {
        ExecutionId = Guid.NewGuid(),
        PipelineId = Guid.NewGuid(),
        PipelineName = "NightlyLoad",
        TriggerSource = "Api",
        RunRoles = ["DataWriter"],
        TenantId = tenant ?? Tenant,
        PersonId = person
    };

    private static Task<Result<IAuthenticationContext>> Judge(ServiceProvider services, PipelineExecutionRequest request)
        => PipelineRequestProcessor.ResolveRunIdentity(services, request, NullLogger<PipelineRequestProcessor>.Instance, TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AMemberOfTheTenantRunsAsThemselvesUnderTheSingleTenantProvider()
    {
        using var services = Services();

        var result = await Judge(services, Request(Member));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue.ShouldNotBeNull().UserId.ShouldBe(Member.ToString());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AMemberOfTheGlobalTenantRunsInAnyTenant()
    {
        using var services = Services();

        var result = await Judge(services, Request(GlobalMember));

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AMemberOfTheGlobalTenantWhoHoldsTheRoleOnlyThereRunsInAnotherTenant()
    {
        _held[(GlobalMember, Tenant)] = [];
        using var services = Services();
        var starter = new TenantRunAuthenticationContext(Guid.NewGuid(), "starter", Tenant, [], []);
        _accessor.Current = starter;

        var result = await Judge(services, Request(GlobalMember));

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        var context = result.ShouldHaveSucceeded().ShouldNotBeNull();
        context.ActiveTenantId.ShouldBe(Tenant);
        context.IsSystemContext.ShouldBeFalse();
        context.Permissions.OrderBy(p => p, StringComparer.Ordinal).ShouldBe(["datasets:read", "datastores:write"]);
        context.Claims.ContainsKey(ClaimDefinitions.globalTenant.Name).ShouldBeFalse();
        _permissionReads.ShouldBe([(true, Tenant), (true, GlobalTenant)]);
        _accessor.Current.ShouldBeSameAs(starter);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AMemberWhoLosesTheRoleInTheGlobalTenantIsRefusedAtTheNextRun()
    {
        _held[(GlobalMember, Tenant)] = [];
        using var services = Services();
        (await Judge(services, Request(GlobalMember))).IsSuccess.ShouldBeTrue();

        _held[(GlobalMember, GlobalTenant)] = ["datasets:read"];
        var next = await Judge(services, Request(GlobalMember));

        next.IsFailure.ShouldBeTrue();
        next.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("RUNPERSON-100832");
        next.CurrentMessage.ShouldNotBeNull().ShouldContain("datastores:write");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData(false, "RUNPERSON-100833")]
    [InlineData(true, "RUNPERSON-100832")]
    public async Task APersonWhoLeavesTheGlobalTenantIsRefusedAtTheNextRunThoughTheRoleRowIsStillThere(bool staysInTheTenant, string code)
    {
        _held[(GlobalMember, Tenant)] = [];
        if (staysInTheTenant)
            _memberships.Add(new UserTenantRow { UserId = GlobalMember, TenantId = Tenant, IsCurrent = true });
        using var services = Services();
        (await Judge(services, Request(GlobalMember))).IsSuccess.ShouldBeTrue();

        _memberships.Single(row => row.UserId == GlobalMember && row.TenantId == GlobalTenant).IsCurrent = false;
        var next = await Judge(services, Request(GlobalMember));

        next.IsFailure.ShouldBeTrue();
        next.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe(code);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonWhoIsNotInTheGlobalTenantGainsNothingFromARoleRowThere()
    {
        _held[(Member, Tenant)] = ["datasets:read"];
        using var services = Services();

        var result = await Judge(services, Request(Member));

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("RUNPERSON-100832");
        _permissionReads.ShouldBe([(true, Tenant)]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonWhoIsNotAMemberIsRefusedAsRunPersonIneligible()
    {
        using var services = Services();

        var result = await Judge(services, Request(Stranger));

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("RUNPERSON-100833");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARunQueuedByAMemberWhoseMembershipIsRemovedBeforeItIsPickedUpIsRefusedWhenJudged()
    {
        using var services = Services();
        var queued = Request(Member);
        (await Judge(services, queued)).IsSuccess.ShouldBeTrue();

        _memberships.Single(m => m.UserId == Member).IsCurrent = false;

        var result = await Judge(services, queued);

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("RUNPERSON-100833");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARunInATenantWithNoRowIsRefusedAndIsNotAnAnswerOfYes()
    {
        using var services = Services();

        var result = await Judge(services, Request(GlobalMember, Guid.Parse("11111111-1111-1111-1111-111111111111")));

        result.IsFailure.ShouldBeTrue();
    }
}
