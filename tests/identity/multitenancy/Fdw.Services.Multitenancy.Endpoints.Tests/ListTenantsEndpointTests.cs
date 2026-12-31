using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Endpoints;
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Claims.Abstractions;

namespace Fdw.Services.Multitenancy.Endpoints.Tests;

/// <summary>
/// FDW-2891: a platform administrator can list deleted companies to find one to restore. Nobody else can, and a list that does not ask
/// for them never reads them.
/// </summary>
[Trait("Category", "Security")]
public sealed class ListTenantsEndpointTests
{
    private static readonly Guid ActiveId = new("11111111-0000-0000-0000-000000000001");
    private static readonly Guid DeletedId = new("11111111-0000-0000-0000-000000000002");
    private static readonly Guid OtherId = new("11111111-0000-0000-0000-000000000003");
    private static readonly Guid SystemId = new("11111111-0000-0000-0000-000000000004");

    private sealed class ListTenants(ITenantProvider tenants, ISystemRoleConfiguration roles)
        : ListTenantsEndpointBase(NullLogger<ListTenantsEndpointBase>.Instance, tenants, roles)
    {
        protected override void ConfigureEndpoint() => AllowAnonymous();
    }

    // Two tenants, and the default tenant's read as the test states it.
    private sealed class ListTenantsOfAPerson(ITenantProvider tenants, ISystemRoleConfiguration roles, DefaultTenantRead defaultTenant)
        : ListTenantsEndpointBase(NullLogger<ListTenantsEndpointBase>.Instance, tenants, roles)
    {
        protected override void ConfigureEndpoint() => AllowAnonymous();

        protected override Task<Result<IEnumerable<ITenant>>> GetTenants(string? userId, bool isAdmin, ListTenantsRequest request, CancellationToken ct) =>
            Task.FromResult(Result<IEnumerable<ITenant>>.Succeeded([Tenant(ActiveId, "active"), Tenant(OtherId, "other")]));

        protected override Task<Result<Guid?>> GetDefaultTenantId(string userId, CancellationToken ct)
        {
            defaultTenant.Reads++;
            return Task.FromResult(defaultTenant.Answer);
        }
    }

    private sealed class DefaultTenantRead(Result<Guid?> answer)
    {
        public Result<Guid?> Answer { get; } = answer;

        public int Reads { get; set; }
    }

    private static ListTenantsOfAPerson ListOfAPerson(DefaultTenantRead defaultTenant, bool platformAdmin = false) =>
        Factory.Create<ListTenantsOfAPerson>(Caller(), Tenants().Object, Roles(platformAdmin), defaultTenant);

    private static Action<DefaultHttpContext> Caller()
        => ctx => ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimDefinitions.sub.Name, Guid.NewGuid().ToString())], "test"));

    private static ISystemRoleConfiguration Roles(bool platformAdmin)
    {
        var roles = new Mock<ISystemRoleConfiguration>();
        roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(platformAdmin);
        return roles.Object;
    }

    private static ITenant Tenant(Guid id, string slug)
    {
        var tenant = new Mock<ITenant>();
        tenant.SetupGet(t => t.Id).Returns(id);
        tenant.SetupGet(t => t.Slug).Returns(slug);
        tenant.SetupGet(t => t.DisplayName).Returns(slug);
        tenant.SetupGet(t => t.IsActive).Returns(true);
        tenant.SetupGet(t => t.IsSelectable).Returns(true);
        tenant.SetupGet(t => t.Implementation).Returns("Normal");
        tenant.SetupGet(t => t.Theme).Returns(new Mock<ITenantTheme>().Object);
        tenant.SetupGet(t => t.AvailableRoles).Returns(["Admin"]);
        return tenant.Object;
    }

    private static ITenant SystemTenant()
    {
        var tenant = new Mock<ITenant>();
        tenant.SetupGet(t => t.Id).Returns(SystemId);
        tenant.SetupGet(t => t.Slug).Returns("platform");
        tenant.SetupGet(t => t.DisplayName).Returns("platform");
        tenant.SetupGet(t => t.IsActive).Returns(true);
        tenant.SetupGet(t => t.Implementation).Returns("System");
        tenant.SetupGet(t => t.IsPermanent).Returns(true);
        tenant.SetupGet(t => t.Theme).Returns(new Mock<ITenantTheme>().Object);
        tenant.SetupGet(t => t.AvailableRoles).Returns(["Admin"]);
        return tenant.Object;
    }

    private static ITenant Inactive()
    {
        var tenant = new Mock<ITenant>();
        tenant.SetupGet(t => t.Id).Returns(Guid.Parse("33333333-0000-0000-0000-000000000003"));
        tenant.SetupGet(t => t.IsActive).Returns(false);
        return tenant.Object;
    }

    // The provider answers every tenant; leaving an inactive one out is the endpoint's own work (FDW-9987).
    private static Mock<ITenantProvider> Tenants(Result<IEnumerable<ITenant>>? deleted = null)
    {
        var tenants = new Mock<ITenantProvider>();
        tenants.Setup(t => t.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<ITenant>>.Succeeded([Tenant(ActiveId, "active"), Inactive()]));
        tenants.Setup(t => t.GetDeleted(It.IsAny<CancellationToken>()))
            .ReturnsAsync(deleted ?? Result<IEnumerable<ITenant>>.Succeeded([Tenant(DeletedId, "deleted")]));
        return tenants;
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ACallerWhoIsNotAPlatformAdministratorIsRefusedTheDeletedListAndNothingIsRead()
    {
        var tenants = Tenants();
        var endpoint = Factory.Create<ListTenants>(Caller(), tenants.Object, Roles(false));

        await endpoint.HandleAsync(new ListTenantsRequest { IncludeDeleted = true }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(403);
        tenants.Verify(t => t.GetDeleted(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnAdministratorWhoAsksGetsTheSystemTenantsTooEachWithItsImplementationAndAListForSwitchingDoesNot()
    {
        var tenants = Tenants();
        tenants.Setup(t => t.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<ITenant>>.Succeeded([Tenant(ActiveId, "active"), SystemTenant()]));
        var configuring = Factory.Create<ListTenants>(Caller(), tenants.Object, Roles(true));
        var switching = Factory.Create<ListTenants>(Caller(), tenants.Object, Roles(true));

        await configuring.HandleAsync(new ListTenantsRequest { IncludeUnselectable = true }, CancellationToken.None);
        await switching.HandleAsync(new ListTenantsRequest(), CancellationToken.None);

        var system = configuring.Response.Single(t => t.Id == SystemId);
        system.Implementation.ShouldBe("System");
        system.IsSelectable.ShouldBeFalse();
        system.IsPermanent.ShouldBeTrue();
        var normal = configuring.Response.Single(t => t.Id == ActiveId);
        normal.Implementation.ShouldBe("Normal");
        normal.IsPermanent.ShouldBeFalse();
        switching.Response.Select(t => t.Id).ShouldBe([ActiveId]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ACallerWhoIsNotAPlatformAdministratorIsRefusedTheSystemTenants()
    {
        var endpoint = Factory.Create<ListTenants>(Caller(), Tenants().Object, Roles(false));

        await endpoint.HandleAsync(new ListTenantsRequest { IncludeUnselectable = true }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APlatformAdministratorGetsTheActiveTenantsAndTheDeletedOnesMarkedDeleted()
    {
        var endpoint = Factory.Create<ListTenants>(Caller(), Tenants().Object, Roles(true));

        await endpoint.HandleAsync(new ListTenantsRequest { IncludeDeleted = true }, CancellationToken.None);

        endpoint.Response.Single(t => t.Id == ActiveId).IsDeleted.ShouldBeFalse();
        endpoint.Response.Single(t => t.Id == DeletedId).IsDeleted.ShouldBeTrue();
        endpoint.Response.Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AListThatDoesNotAskForDeletedTenantsNeverReadsThem()
    {
        var tenants = Tenants();
        var endpoint = Factory.Create<ListTenants>(Caller(), tenants.Object, Roles(true));

        await endpoint.HandleAsync(new ListTenantsRequest(), CancellationToken.None);

        endpoint.Response.ShouldHaveSingleItem().Id.ShouldBe(ActiveId);
        tenants.Verify(t => t.GetDeleted(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AFailedReadOfDeletedTenantsIsAnsweredAsAFailureNotAsAShorterList()
    {
        var failed = Failure.From(new GenericMessage("the store is down"));
        var endpoint = Factory.Create<ListTenants>(Caller(), Tenants(failed).Object, Roles(true));

        await endpoint.HandleAsync(new ListTenantsRequest { IncludeDeleted = true }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(500);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AFailedReadOfTheDefaultTenantIsAnsweredWithItsOwnStatusNotAsAListWithoutADefault()
    {
        var failed = Failure.From(TenantEndpointLog<ListTenantsEndpointBase>.DeletedTenantsRequirePlatformAdministrator(NullLogger<ListTenantsEndpointBase>.Instance));
        var endpoint = ListOfAPerson(new DefaultTenantRead(failed));

        await endpoint.HandleAsync(new ListTenantsRequest(), TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(403);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ACancelledReadOfTheDefaultTenantIsAnsweredAsACancel()
    {
        var endpoint = ListOfAPerson(new DefaultTenantRead(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<Guid?>()));

        await endpoint.HandleAsync(new ListTenantsRequest(), TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(499);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task APersonWithoutADefaultTenantGetsTheListWithNone()
    {
        var endpoint = ListOfAPerson(new DefaultTenantRead(Result<Guid?>.NoValue()));

        await endpoint.HandleAsync(new ListTenantsRequest(), TestContext.Current.CancellationToken);

        endpoint.Response.Select(t => t.Id).ShouldBe([ActiveId, OtherId]);
        endpoint.Response.ShouldAllBe(t => !t.IsDefault);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task APersonsDefaultTenantIsMarked()
    {
        var endpoint = ListOfAPerson(new DefaultTenantRead(Result<Guid?>.Succeeded(ActiveId)));

        await endpoint.HandleAsync(new ListTenantsRequest(), TestContext.Current.CancellationToken);

        endpoint.Response.Single(t => t.IsDefault).Id.ShouldBe(ActiveId);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task AnAdministratorsListDoesNotReadADefaultTenant()
    {
        var defaultTenant = new DefaultTenantRead(Failure.From(new GenericMessage("the store is down")));
        var endpoint = ListOfAPerson(defaultTenant, platformAdmin: true);

        await endpoint.HandleAsync(new ListTenantsRequest(), TestContext.Current.CancellationToken);

        endpoint.Response.Select(t => t.Id).ShouldBe([ActiveId, OtherId]);
        defaultTenant.Reads.ShouldBe(0);
    }
}
