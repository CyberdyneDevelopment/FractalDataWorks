using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Users.Abstractions;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>
/// What one scenario of AudienceSignIns.feature holds (FDW-8366). The audience endpoints and the sign-ins (<see cref="RealSignIns"/>) are
/// the real ones. The users, the tenants and the audit are stand-ins.
/// </summary>
internal sealed class AudienceSignInScenario
{
    private readonly Dictionary<string, UserImplementationConfiguration> _users = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Guid> _tenants = new(StringComparer.Ordinal);
    private readonly RealSignIns _signIns;

    public AudienceSignInScenario(RealSignIns signIns) => _signIns = signIns;

    /// <summary>Gets the status of the answer to the last change.</summary>
    public int Status { get; private set; }

    /// <summary>Adds a user with an audience.</summary>
    /// <param name="username">The user.</param>
    /// <param name="audience">The tenant it serves.</param>
    public void Add(string username, string audience)
        => _users[username] = new UserImplementationConfiguration { Id = Guid.CreateVersion7(), Username = username, AudienceTenantId = Tenant(audience) };

    /// <summary>Signs a user in: an access token and a session, kept as the ones the user has.</summary>
    /// <param name="username">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the user is signed in.</returns>
    public Task SignIn(string username, CancellationToken cancellationToken) => _signIns.SignIn(username, _users[username].Id, cancellationToken);

    /// <summary>Whether the access token and the session the user has are accepted.</summary>
    /// <param name="username">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether each is accepted.</returns>
    public Task<(bool Token, bool Session)> Accepted(string username, CancellationToken cancellationToken)
        => _signIns.Accepted(username, cancellationToken);

    /// <summary>Whether a token and a session the user gets now are accepted.</summary>
    /// <param name="username">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether each is accepted.</returns>
    public Task<(bool Token, bool Session)> AcceptedAfterSigningInAgain(string username, CancellationToken cancellationToken)
        => _signIns.AcceptedAfterSigningInAgain(username, _users[username].Id, cancellationToken);

    /// <summary>Changes a user's audience through the endpoint: to a tenant, or to none.</summary>
    /// <param name="username">The user.</param>
    /// <param name="audience">The tenant, or null to remove the audience.</param>
    /// <param name="platformAdministrator">Whether the caller is a platform administrator.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task Change(string username, string? audience, bool platformAdministrator, CancellationToken cancellationToken)
    {
        if (audience is not null)
        {
            var set = Factory.Create<SetAudience>(Context(platformAdministrator), Users(), Tenants());
            await set.HandleAsync(new SetUserAudienceRequest { IdOrName = username, TenantId = Tenant(audience) }, cancellationToken);
            Status = set.HttpContext.Response.StatusCode;
            return;
        }

        var clear = Factory.Create<ClearAudience>(Context(platformAdministrator), Users());
        await clear.HandleAsync(new UserScopedRequest { IdOrName = username }, cancellationToken);
        Status = clear.HttpContext.Response.StatusCode;
    }

    private Guid Tenant(string name) => _tenants.TryGetValue(name, out var known) ? known : _tenants[name] = Guid.CreateVersion7();

    private IUserConfigurationProvider Users()
    {
        var users = new Mock<IUserConfigurationProvider>();
        users.Setup(u => u.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string username, CancellationToken _) => Result<IUserImplementationConfiguration>.Succeeded(_users[username]));
        users.Setup(u => u.Change(
                It.IsAny<Guid>(), It.IsAny<Func<IUserImplementationConfiguration, Result>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, Func<IUserImplementationConfiguration, Result> change, CancellationToken _) =>
            {
                var user = _users.Values.Single(held => held.Id == id);
                var changed = change(user);
                return changed.IsFailure
                    ? changed.PassUp<IUserImplementationConfiguration>()
                    : Result<IUserImplementationConfiguration>.Succeeded(user);
            });
        return users.Object;
    }

    private static ITenantProvider Tenants()
    {
        var tenants = new Mock<ITenantProvider>();
        tenants.Setup(t => t.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => Result<ITenant>.Succeeded(Mock.Of<ITenant>(t => t.Id == id)));
        return tenants.Object;
    }

    private Action<DefaultHttpContext> Context(bool platformAdministrator)
        => context =>
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimDefinitions.sub.Name, Guid.CreateVersion7().ToString())], "test"));
            var roles = new Mock<ISystemRoleConfiguration>();
            roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(platformAdministrator);
            var audit = new Mock<IAdministrativeAudit>();
            audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
            context.AddTestServices(services =>
            {
                services.AddSingleton(roles.Object);
                services.AddSingleton(audit.Object);
                services.AddSingleton(_signIns.Revocations);
                services.AddSingleton(new UserAudiencePolicy(false));
            });
        };

    private sealed class SetAudience(IUserConfigurationProvider users, ITenantProvider tenants)
        : SetUserAudienceEndpointBase(users, tenants, NullLogger<SetUserAudienceEndpointBase>.Instance);

    private sealed class ClearAudience(IUserConfigurationProvider users)
        : ClearUserAudienceEndpointBase(users, NullLogger<ClearUserAudienceEndpointBase>.Instance);
}
