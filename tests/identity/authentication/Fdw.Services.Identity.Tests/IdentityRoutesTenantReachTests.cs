using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.Identity.ClientCredentials;
using Fdw.Services.Identity.Endpoints;
using Fdw.Web.RestEndpoints.Models;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Identity.Tests;

/// <summary>
/// FDW-9266: the identity routes answer the tenants the caller reaches. Two tenants each hold an identity, and a name that both of them use: a caller who
/// reaches one tenant lists, queries, name-checks and verifies that tenant's identities and finds nothing of the other's, and a caller who reaches both
/// finds both. The routes are the real route bases; the identities are an in-memory provider that answers a query by its filter, as the store does.
/// </summary>
public sealed class IdentityRoutesTenantReachTests
{
    private static readonly Guid TenantA = Guid.Parse("66660000-0000-0000-0000-00000000000a");
    private static readonly Guid TenantB = Guid.Parse("66660000-0000-0000-0000-00000000000b");
    private static readonly Guid OwnedByA = Guid.Parse("66661111-0000-0000-0000-00000000000a");
    private static readonly Guid OwnedByB = Guid.Parse("66661111-0000-0000-0000-00000000000b");
    private const string OnlyB = "billing-b";
    private const string Shared = "reports";
    private const string Audience = "api://target";

    private static readonly (DomainConfiguration Row, Guid Tenant)[] Held =
    [
        (new DomainConfiguration { Id = OwnedByA, Name = Shared, Domain = "IdentityService", Implementation = "ClientCredentials" }, TenantA),
        (new DomainConfiguration { Id = OwnedByB, Name = Shared, Domain = "IdentityService", Implementation = "ClientCredentials" }, TenantB),
        (new DomainConfiguration { Id = Guid.Parse("66661111-0000-0000-0000-0000000000bb"), Name = OnlyB, Domain = "IdentityService", Implementation = "ClientCredentials" }, TenantB),
    ];

    // A caller who reaches the tenants named: one tenant (acting in it), or everything (acting in the global tenant), or nothing.
    private static ExecutionTenantScope ActingIn(Guid tenant) => ExecutionTenantScope.Only(tenant);

    private static ExecutionTenantScope ActingGlobally => ExecutionTenantScope.EveryBut(Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"));

    // The provider answers a query the way the store does: the rows the filter keeps, which here are the conditions on Name and TenantId.
    private static bool Keeps(IFilterNode node, DomainConfiguration row, Guid tenant)
    {
        if (node is FilterGroup group)
            return group.Nodes.All(inner => Keeps(inner, row, tenant));

        var condition = (FilterCondition)node;
        if (condition.PropertyName == nameof(DomainConfiguration.Name))
            return string.Equals(row.Name, (string?)condition.Value, StringComparison.OrdinalIgnoreCase);

        if (condition.PropertyName == "TenantId")
            return condition.Operator.Name == "Equal" ? tenant == (Guid)condition.Value! : tenant != (Guid)condition.Value!;

        throw new InvalidOperationException($"The in-memory identities answer no condition on '{condition.PropertyName}'.");
    }

    private static Mock<IIdentityServiceConfigurationProvider> Provider()
    {
        var provider = new Mock<IIdentityServiceConfigurationProvider>();
        provider.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DomainQuery query, CancellationToken token) =>
            {
                var kept = Held.Where(held => query.Filter?.Root is not { } root || Keeps(root, held.Row, held.Tenant)).Select(held => held.Row).ToList();
                return Result<ConfigurationPage<DomainConfiguration>>.Succeeded(
                    new ConfigurationPage<DomainConfiguration>(query.Skip, query.Take, false, _ => kept.ToAsyncEnumerable()));
            });
        return provider;
    }

    private static Action<DefaultHttpContext> Services(ExecutionTenantScope reach, Mock<IIdentityServiceConfigurationProvider> provider, Stream body)
        => context =>
        {
            context.Response.Body = body;
            var scopes = new Mock<IExecutionTenantScopes>();
            scopes.Setup(s => s.ToReachRows(It.IsAny<IAuthenticationContext?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<ExecutionTenantScope>.Succeeded(reach));
            var accessor = new Mock<IAuthenticationContextAccessor>();
            context.AddTestServices(services =>
            {
                services.AddSingleton(scopes.Object);
                services.AddSingleton(accessor.Object);
                services.AddSingleton(provider.Object);
            });
        };

    private static async Task<List<string>> Named(ConfigurationPage<DomainConfiguration> page)
    {
        var names = new List<string>();
        await foreach (var row in page.Items)
            names.Add($"{row.Name}/{row.Id:N}");
        return names;
    }

    private sealed class ListRoute(IIdentityServiceConfigurationProvider provider) : ListIdentitiesEndpointBase(NullLogger<ListIdentitiesEndpointBase>.Instance)
    {
        protected override IIdentityServiceConfigurationProvider Identities { get; } = provider;

        public Task<Result<ConfigurationPage<DomainConfiguration>>> Page(CancellationToken ct)
            => LoadPage(new PaginatedListRequest { Skip = 0, Take = 50 }, ct);
    }

    private sealed class QueryRoute(IIdentityServiceConfigurationProvider provider) : QueryIdentitiesEndpointBase(NullLogger<QueryIdentitiesEndpointBase>.Instance, provider)
    {
        protected override IReadOnlyList<QueryableField> QueryableFields => [];

        public Task<Result<IFilterExpression?>> Scope(CancellationToken ct) => ScopeFilterForCaller(ct);
    }

    private sealed class CreateRoute(IIdentityServiceConfigurationProvider provider)
        : CreateIdentityEndpointBase<ClientCredentialsConfiguration, CreateIdentityRequest>(NullLogger<CreateIdentityEndpointBase<ClientCredentialsConfiguration, CreateIdentityRequest>>.Instance)
    {
        protected override IIdentityServiceConfigurationProvider Identities { get; } = provider;

        protected override ClientCredentialsConfiguration CreateTypedBody(CreateIdentityRequest request, Guid identityId) => new() { Id = identityId };

        protected override IdentityDetailResponse MapToDetail(ClientCredentialsConfiguration typedBody) => new() { Id = typedBody.Id, Name = typedBody.Name };

        public Task<Result<bool>> Exists(string name, CancellationToken ct) => CheckExists(new CreateIdentityRequest { Name = name }, ct);
    }

    private sealed class VerifyRoute(IIdentityServiceProvider identities) : VerifyIdentityEndpointBase
    {
        protected override IIdentityServiceProvider Identities { get; } = identities;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheListShowsOnlyTheIdentitiesOfTheTenantTheCallerReaches()
    {
        using var body = new MemoryStream();
        var route = Factory.Create<ListRoute>(Services(ActingIn(TenantA), Provider(), body), Provider().Object);

        var page = await route.Page(TestContext.Current.CancellationToken);

        (await Named(page.ShouldHaveSucceeded()!)).ShouldBe([$"{Shared}/{OwnedByA:N}"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheListShowsTheIdentitiesOfEveryTenantToTheCallerWhoReachesEveryTenant()
    {
        using var body = new MemoryStream();
        var route = Factory.Create<ListRoute>(Services(ActingGlobally, Provider(), body), Provider().Object);

        var page = await route.Page(TestContext.Current.CancellationToken);

        (await Named(page.ShouldHaveSucceeded()!)).Count.ShouldBe(3);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheQueryIsHeldToTheTenantTheCallerReaches()
    {
        using var body = new MemoryStream();
        var route = Factory.Create<QueryRoute>(Services(ActingIn(TenantA), Provider(), body), Provider().Object);

        var scope = await route.Scope(TestContext.Current.CancellationToken);

        var term = scope.ShouldHaveSucceeded().ShouldBeOfType<FilterExpression>().Root.ShouldBeOfType<FilterCondition>();
        term.PropertyName.ShouldBe("TenantId");
        term.Value.ShouldBe(TenantA);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheNameCheckOfACreateDoesNotFindANameAnotherTenantHolds()
    {
        using var body = new MemoryStream();
        var route = Factory.Create<CreateRoute>(Services(ActingIn(TenantA), Provider(), body), Provider().Object);

        var other = await route.Exists(OnlyB, TestContext.Current.CancellationToken);
        var own = await route.Exists(Shared, TestContext.Current.CancellationToken);

        other.ShouldHaveSucceeded().ShouldBeFalse();
        own.ShouldHaveSucceeded().ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task VerifyAnswersAnIdentityOfAnotherTenantAsAMissingOneAndSendsNothing()
    {
        var identities = new Mock<IIdentityServiceProvider>();
        using var body = new MemoryStream();
        var route = Factory.Create<VerifyRoute>(Services(ActingIn(TenantA), Provider(), body), identities.Object);

        await route.HandleAsync(new VerifyIdentityRequest { Name = OnlyB, Audience = Audience }, TestContext.Current.CancellationToken);
        var absent = Encoding.UTF8.GetString(body.ToArray());

        route.HttpContext.Response.StatusCode.ShouldBe(404);
        identities.Verify(i => i.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        identities.Verify(i => i.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        // A name no tenant holds is answered with the same words, so the two cannot be told apart.
        using var missingBody = new MemoryStream();
        var missing = Factory.Create<VerifyRoute>(Services(ActingIn(TenantA), Provider(), missingBody), identities.Object);
        await missing.HandleAsync(new VerifyIdentityRequest { Name = "nobody-holds-this", Audience = Audience }, TestContext.Current.CancellationToken);

        missing.HttpContext.Response.StatusCode.ShouldBe(404);
        absent.Replace(OnlyB, "-", StringComparison.Ordinal).ShouldBe(Encoding.UTF8.GetString(missingBody.ToArray()).Replace("nobody-holds-this", "-", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task VerifyComposesTheIdentityOfTheTenantTheCallerReachesWhenTwoTenantsUseTheName()
    {
        var identities = new Mock<IIdentityServiceProvider>();
        var service = new Mock<IIdentityService>();
        service.Setup(s => s.ServiceType).Returns("ClientCredentials");
        service.Setup(s => s.Acquire(It.IsAny<IdentityTokenRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage(Fdw.Messages.MessageSeverity.Error, "the provider refused")));
        identities.Setup(i => i.Get(OwnedByA, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IIdentityService>.Succeeded(service.Object));
        using var body = new MemoryStream();
        var route = Factory.Create<VerifyRoute>(Services(ActingIn(TenantA), Provider(), body), identities.Object);

        await route.HandleAsync(new VerifyIdentityRequest { Name = Shared, Audience = Audience }, TestContext.Current.CancellationToken);

        route.HttpContext.Response.StatusCode.ShouldBe(200);
        identities.Verify(i => i.Get(OwnedByA, It.IsAny<CancellationToken>()), Times.Once);
        identities.Verify(i => i.Get(OwnedByB, It.IsAny<CancellationToken>()), Times.Never);
    }

    // FDW-10742: an identity that cannot be read answers the read's own status, and one that is not there still answers 404.
    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData("TEST-71001", 502)]
    [InlineData("TEST-31001", 404)]
    public async Task VerifyAnswersTheStatusOfTheFailureThatStoppedIt(string code, int status)
    {
        var identities = new Mock<IIdentityServiceProvider>();
        identities.Setup(i => i.Get(OwnedByA, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage(Fdw.Messages.MessageSeverity.Error, "the read stopped", code)));
        using var body = new MemoryStream();
        var route = Factory.Create<VerifyRoute>(Services(ActingIn(TenantA), Provider(), body), identities.Object);

        await route.HandleAsync(new VerifyIdentityRequest { Name = Shared, Audience = Audience }, TestContext.Current.CancellationToken);

        route.HttpContext.Response.StatusCode.ShouldBe(status);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallerWhoReachesNoTenantIsRefusedOnTheList()
    {
        using var body = new MemoryStream();
        var route = Factory.Create<ListRoute>(Services(ExecutionTenantScope.Nothing, Provider(), body), Provider().Object);

        var page = await route.Page(TestContext.Current.CancellationToken);

        page.IsFailure.ShouldBeTrue();
    }
}
