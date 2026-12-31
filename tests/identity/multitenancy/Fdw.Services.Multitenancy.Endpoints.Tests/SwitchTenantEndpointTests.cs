using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Clients.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Multitenancy.Endpoints.Tests;

/// <summary>Tests for the endpoint that switches the tenant a person acts in (FDW-10498).</summary>
[Trait("Category", "Security")]
public sealed class SwitchTenantEndpointTests
{
    private static readonly Guid Tenant = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid User = new("55555555-0000-0000-0000-000000000001");

    private sealed class Switch(ITenantProvider tenants, ITenantAccess access) : SwitchTenantEndpointBase(NullLogger<SwitchTenantEndpointBase>.Instance, tenants, access)
    {
        public int Issued { get; private set; }

        protected override void ConfigureEndpoint() => AllowAnonymous();

        protected override Task<Result<(string AccessToken, DateTimeOffset ExpiresAt)>> GenerateNewToken(string userId, ITenant tenant, CancellationToken ct)
        {
            Issued++;
            return Task.FromResult(
                Result<(string AccessToken, DateTimeOffset ExpiresAt)>.Succeeded(("token-for-tenant", DateTimeOffset.UtcNow.AddHours(1))));
        }
    }

    private static Switch Endpoint(string implementation, bool isSelectable, bool isMember)
        => Endpoint(implementation, isSelectable, Result<bool>.Succeeded(isMember));

    private static Switch Endpoint(string implementation, bool isSelectable, Result<bool> membership)
    {
        var tenant = new Mock<ITenant>();
        tenant.SetupGet(t => t.Id).Returns(Tenant);
        tenant.SetupGet(t => t.Name).Returns(implementation);
        tenant.SetupGet(t => t.Slug).Returns("acme");
        tenant.SetupGet(t => t.IsActive).Returns(true);
        tenant.SetupGet(t => t.Implementation).Returns(implementation);
        tenant.SetupGet(t => t.IsSelectable).Returns(isSelectable);
        tenant.SetupGet(t => t.AvailableRoles).Returns([]);
        tenant.SetupGet(t => t.Theme).Returns(new Mock<ITenantTheme>().Object);
        var tenants = new Mock<ITenantProvider>();
        tenants.Setup(t => t.Get(Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(Result<ITenant>.Succeeded(tenant.Object));
        var access = new Mock<ITenantAccess>();
        access.Setup(a => a.ValidateTenantAccess(Tenant, User.ToString(), It.IsAny<CancellationToken>())).ReturnsAsync(membership);
        return Factory.Create<Switch>(
            (Action<DefaultHttpContext>)(ctx => ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimDefinitions.sub.Name, User.ToString())], "test"))),
            tenants.Object, access.Object);
    }

    [Theory]
    [InlineData("Normal")]
    [InlineData("Global")]
    [Trait("Priority", "P0")]
    public async Task AMemberSwitchesIntoATenantPeopleActIn(string implementation)
    {
        var endpoint = Endpoint(implementation, isSelectable: true, isMember: true);

        await endpoint.HandleAsync(new SwitchTenantRequest { TenantId = Tenant }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.AccessToken.ShouldBe("token-for-tenant");
        endpoint.Response.Tenant!.Id.ShouldBe(Tenant);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ASystemTenantIsRefusedForAMemberTooAndNoTokenIsIssued()
    {
        var endpoint = Endpoint("System", isSelectable: false, isMember: true);

        await endpoint.HandleAsync(new SwitchTenantRequest { TenantId = Tenant }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(403);
        endpoint.Issued.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AMembershipThatCannotBeReadAnswersItsOwnFailureAndNoTokenIsIssued()
    {
        var endpoint = Endpoint("Normal", isSelectable: true, Failure.From(new GenericMessage(MessageSeverity.Error, "the store is down", "TEST-81010", "Test")));

        await endpoint.HandleAsync(new SwitchTenantRequest { TenantId = Tenant }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(503);
        endpoint.Issued.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APersonWithoutAMembershipIsRefusedAndNoTokenIsIssued()
    {
        var endpoint = Endpoint("Normal", isSelectable: true, isMember: false);

        await endpoint.HandleAsync(new SwitchTenantRequest { TenantId = Tenant }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(403);
        endpoint.Issued.ShouldBe(0);
    }

    // FDW-10742: a membership that cannot be read is not a membership that is not there.
    [Fact]
    [Trait("Priority", "P0")]
    public async Task AMembershipThatCannotBeReadIsAnsweredWithTheReadsFailureAndNoTokenIsIssued()
    {
        var endpoint = Endpoint("Normal", isSelectable: true, Failure.From(new Fdw.Messages.GenericMessage(Fdw.Messages.MessageSeverity.Error, "the store is down", "TEST-71001")));

        await endpoint.HandleAsync(new SwitchTenantRequest { TenantId = Tenant }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(502);
        endpoint.Issued.ShouldBe(0);
    }
}
