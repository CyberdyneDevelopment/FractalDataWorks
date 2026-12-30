using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.Endpoints;
using Fdw.Services.TokenManagers.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authorization.Tests;

/// <summary>
/// FDW-5222: deleting a role removes its assignments with it, so the endpoint reads who held the role before the delete. The holders'
/// sessions still carry the role's grants, and they are ended from that list before the delete and again after it (FDW-8504): once the role
/// is gone the request cannot be sent again.
/// </summary>
public sealed class DeleteRoleEndpointTests
{
    private static readonly Guid RoleId = Guid.Parse("bbbbbbbb-0000-0000-0000-0000000000a1");
    private static readonly Guid Holder = Guid.Parse("0a1b2c3d-0000-0000-0000-00000000000a");
    private static readonly Guid TenantId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private sealed class DeleteRole(IRoleConfigurationProvider roles, IUserRoleConfigurationProvider userRoles, ITokenRevocationStore revocations)
        : DeleteRoleEndpointBase(NullLogger<DeleteRoleEndpointBase>.Instance, roles, userRoles, revocations)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private static Action<DefaultHttpContext> Caller()
        => ctx =>
        {
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString())], "test"));
            var guard = new Mock<IPlatformAdministratorGuard>();
            guard.Setup(g => g.CanDeleteRole(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
            var audit = new Mock<IAdministrativeAudit>();
            audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());

            // The caller acts in the tenant that owns the role, which is what a delete of a tenant's own role needs (FDW-8504).
            var accessor = new Mock<IAuthenticationContextAccessor>();
            accessor.SetupProperty(a => a.Current, Mock.Of<IAuthenticationContext>(c => c.ActiveTenantId == TenantId));
            ctx.AddTestServices(s =>
            {
                s.AddSingleton(guard.Object);
                s.AddSingleton(audit.Object);
                s.AddSingleton(accessor.Object);
                s.AddSingleton(Mock.Of<ISystemRoleConfiguration>());
            });
        };

    private static Mock<IRoleConfigurationProvider> Roles(List<string> steps, Action onDelete)
    {
        var role = new Mock<IRoleImplementationConfiguration>();
        role.SetupGet(r => r.Id).Returns(RoleId);
        role.SetupGet(r => r.Name).Returns("Analyst");
        role.SetupGet(r => r.TenantId).Returns(TenantId);
        role.SetupGet(r => r.IsTenantScoped).Returns(true);
        var roles = new Mock<IRoleConfigurationProvider>();
        roles.Setup(r => r.Get("Analyst", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IRoleImplementationConfiguration>.Succeeded(role.Object));
        roles.Setup(r => r.Delete(RoleId, It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                steps.Add("delete");
                onDelete();
            })
            .ReturnsAsync(Result.Succeeded());
        return roles;
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task TheHoldersAreReadBeforeTheDeleteAndTheirSessionsEndBeforeAndAfterIt()
    {
        var steps = new List<string>();
        var held = new List<IUserRoleImplementationConfiguration>
        {
            new UserRoleImplementationConfiguration { Id = Guid.NewGuid(), UserId = Holder.ToString("D"), RoleId = RoleId },
        };
        var userRoles = new Mock<IUserRoleConfigurationProvider>();
        userRoles
            .Setup(p => p.Find(It.IsAny<Func<IUserRoleImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .Callback(() => steps.Add("holders"))
            .ReturnsAsync((Func<IUserRoleImplementationConfiguration, bool> match, CancellationToken _) =>
                Result<IReadOnlyList<IUserRoleImplementationConfiguration>>.Succeeded([.. held.Where(match)]));

        // The delete removes the assignments with the role, as the role provider does: read afterwards, nobody holds it.
        var roles = Roles(steps, held.Clear);
        var revocations = new Mock<ITokenRevocationStore>();
        revocations
            .Setup(r => r.RevokeAll(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .Callback((Guid _, DateTimeOffset _, CancellationToken _) => steps.Add("sessions"))
            .ReturnsAsync(Result.Succeeded());
        var endpoint = Factory.Create<DeleteRole>(Caller(), roles.Object, userRoles.Object, revocations.Object);

        await endpoint.HandleAsync(new GetRoleRequest { Name = "Analyst" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(204);
        steps.ToArray().ShouldBe(new[] { "holders", "sessions", "delete", "sessions" });
        revocations.Verify(r => r.RevokeAll(Holder, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    /// <summary>
    /// FDW-5655: the cut-off is the moment the change happened at full clock precision, never rounded to the second; a
    /// sign-in that follows it in the same second must read as after it. RoleHolderSessions.End writes it, for role
    /// delete and for setting a role's permissions alike.
    /// </summary>
    [Fact]
    [Trait("Priority", "P1")]
    public async Task TheHoldersCutOffIsTheMomentOfTheDeleteUnrounded()
    {
        var held = new List<IUserRoleImplementationConfiguration>
        {
            new UserRoleImplementationConfiguration { Id = Guid.NewGuid(), UserId = Holder.ToString("D"), RoleId = RoleId },
        };
        var userRoles = new Mock<IUserRoleConfigurationProvider>();
        userRoles
            .Setup(p => p.Find(It.IsAny<Func<IUserRoleImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Func<IUserRoleImplementationConfiguration, bool> match, CancellationToken _) =>
                Result<IReadOnlyList<IUserRoleImplementationConfiguration>>.Succeeded([.. held.Where(match)]));
        var cutOffs = new List<DateTimeOffset>();
        var revocations = new Mock<ITokenRevocationStore>();
        revocations
            .Setup(r => r.RevokeAll(Holder, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .Callback((Guid _, DateTimeOffset revokedAt, CancellationToken _) => cutOffs.Add(revokedAt))
            .ReturnsAsync(Result.Succeeded());
        var endpoint = Factory.Create<DeleteRole>(Caller(), Roles([], held.Clear).Object, userRoles.Object, revocations.Object);

        var before = DateTimeOffset.UtcNow;
        await endpoint.HandleAsync(new GetRoleRequest { Name = "Analyst" }, CancellationToken.None);
        var after = DateTimeOffset.UtcNow;

        // One before the delete and one after it.
        cutOffs.Count.ShouldBe(2);
        cutOffs[0].ShouldBeInRange(before, after);
        cutOffs[1].ShouldBeInRange(cutOffs[0], after);
    }

    [Fact]
    public async Task WhenTheHoldersCannotBeReadTheRoleIsNotDeleted()
    {
        var steps = new List<string>();
        var userRoles = new Mock<IUserRoleConfigurationProvider>();
        userRoles
            .Setup(p => p.Find(It.IsAny<Func<IUserRoleImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("the assignments could not be read")));
        var roles = Roles(steps, () => { });
        var endpoint = Factory.Create<DeleteRole>(Caller(), roles.Object, userRoles.Object, Mock.Of<ITokenRevocationStore>());

        await endpoint.HandleAsync(new GetRoleRequest { Name = "Analyst" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBeGreaterThanOrEqualTo(400);
        steps.ShouldBeEmpty();
    }

    /// <summary>
    /// FDW-7895: the role was deleted, so its audit runs to the end whatever the caller's token says, and the delete is answered as done.
    /// </summary>
    [Fact]
    public async Task ARoleDeleteWhoseAuditTheCallerCancelsIsStillRecordedAndAnswered204()
    {
        var audit = new Mock<IAdministrativeAudit>(MockBehavior.Strict);
        audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.Is<CancellationToken>(t => t.CanBeCanceled)))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult());
        audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.Is<CancellationToken>(t => !t.CanBeCanceled))).ReturnsAsync(Result.Succeeded());
        var guard = new Mock<IPlatformAdministratorGuard>();
        guard.Setup(g => g.CanDeleteRole(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var userRoles = new Mock<IUserRoleConfigurationProvider>();
        userRoles
            .Setup(p => p.Find(It.IsAny<Func<IUserRoleImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IUserRoleImplementationConfiguration>>.Succeeded([]));
        var endpoint = Factory.Create<DeleteRole>(
            ctx =>
            {
                ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString())], "test"));

                // The caller acts in the tenant that owns the role, as Caller() states (FDW-8504).
                var accessor = new Mock<IAuthenticationContextAccessor>();
                accessor.SetupProperty(a => a.Current, Mock.Of<IAuthenticationContext>(c => c.ActiveTenantId == TenantId));
                ctx.AddTestServices(s =>
                {
                    s.AddSingleton(guard.Object);
                    s.AddSingleton(audit.Object);
                    s.AddSingleton(accessor.Object);
                    s.AddSingleton(Mock.Of<ISystemRoleConfiguration>());
                });
            },
            Roles([], () => { }).Object, userRoles.Object, new Mock<ITokenRevocationStore>().Object);
        using var caller = new CancellationTokenSource();

        await endpoint.HandleAsync(new GetRoleRequest { Name = "Analyst" }, caller.Token);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(204);
        audit.Verify(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.Is<CancellationToken>(t => !t.CanBeCanceled)), Times.Once);
    }
}
