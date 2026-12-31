using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Multitenancy.Endpoints.Tests;

/// <summary>Tests for the endpoint that answers one tenant to a person who may act in it (FDW-10709).</summary>
[Trait("Category", "Security")]
public sealed class GetTenantEndpointTests
{
    private static readonly Guid Tenant = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid User = new("55555555-0000-0000-0000-000000000001");

    private sealed class Read(ITenantProvider tenants, ITenantAccess access, ISystemRoleConfiguration roles)
        : GetTenantEndpointBase(NullLogger<GetTenantEndpointBase>.Instance, tenants, access, roles)
    {
        protected override void ConfigureEndpoint() => AllowAnonymous();
    }

    private static Read Endpoint(Result<bool> check)
    {
        var tenant = new Mock<ITenant>();
        tenant.SetupGet(t => t.Id).Returns(Tenant);
        var tenants = new Mock<ITenantProvider>();
        tenants.Setup(t => t.Get(Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(Result<ITenant>.Succeeded(tenant.Object));
        var access = new Mock<ITenantAccess>();
        access.Setup(a => a.ValidateTenantAccess(Tenant, User.ToString(), It.IsAny<CancellationToken>())).ReturnsAsync(check);
        return Factory.Create<Read>(
            (Action<DefaultHttpContext>)(ctx => ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimDefinitions.sub.Name, User.ToString())], "test"))),
            tenants.Object, access.Object, new Mock<ISystemRoleConfiguration>().Object);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APersonWithoutAMembershipIsRefused()
    {
        var endpoint = Endpoint(Result<bool>.Succeeded(false));

        await endpoint.HandleAsync(new GetTenantRequest { Id = Tenant.ToString() }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ACheckThatFailsIsAnsweredAsItsOwnFailureAndNotAsARefusal()
    {
        var endpoint = Endpoint(Failure.From(new GenericMessage(MessageSeverity.Error, "the memberships did not answer", "TEST-71000", "Test")));

        await endpoint.HandleAsync(new GetTenantRequest { Id = Tenant.ToString() }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(502);
    }
}
