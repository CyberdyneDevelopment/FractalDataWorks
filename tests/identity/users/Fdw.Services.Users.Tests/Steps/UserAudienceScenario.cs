using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users.Abstractions;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Users.Tests.Steps;

/// <summary>
/// What one scenario of UserAudience.feature holds (FDW-8366): the user, the tenants and the caller, and what the real endpoints stored,
/// recorded and answered. The stores behind the endpoints are stand-ins.
/// </summary>
internal sealed class UserAudienceScenario
{
    private readonly Dictionary<string, Guid> _tenants = new(StringComparer.Ordinal);

    /// <summary>Gets the user's id.</summary>
    public Guid UserId { get; } = Guid.CreateVersion7();

    /// <summary>Gets the user's username.</summary>
    public string Username { get; private set; } = string.Empty;

    /// <summary>Gets or sets the stored audience.</summary>
    public Guid? Stored { get; set; }

    /// <summary>Gets the number of changes stored.</summary>
    public int Stores { get; private set; }

    /// <summary>Gets when the last change was stored; null when none was.</summary>
    public DateTimeOffset? StoredAt { get; private set; }

    /// <summary>Gets the users whose sign-ins were ended, each with the moment up to which they were.</summary>
    public List<(Guid UserId, DateTimeOffset CutOff)> Ended { get; } = [];

    /// <summary>Gets the changes recorded.</summary>
    public List<AdministrativeChangeEntry> Recorded { get; } = [];

    /// <summary>Gets or sets a value indicating whether the caller is a platform administrator.</summary>
    public bool PlatformAdministrator { get; set; }

    /// <summary>Gets or sets a value indicating whether the caller holds the Admin role where it acts.</summary>
    public bool HoldsAdminRole { get; set; }

    /// <summary>Gets or sets the tenant the caller acts in; null when the scenario states none.</summary>
    public Guid? ActingIn { get; set; }

    /// <summary>Gets or sets the tenant the user is homed in.</summary>
    public Guid? Home { get; set; }

    /// <summary>Gets or sets a value indicating whether the host lets a tenant's administrator use its own tenant.</summary>
    public bool OwnTenantAllowed { get; set; }

    /// <summary>Gets the number of times a user was read.</summary>
    public int UserReads { get; private set; }

    /// <summary>Gets the number of times a tenant was read.</summary>
    public int TenantReads { get; private set; }

    /// <summary>Gets or sets a value indicating whether the users cannot be written.</summary>
    public bool UsersUnwritable { get; set; }

    /// <summary>Gets or sets a value indicating whether changes cannot be recorded.</summary>
    public bool Unrecordable { get; set; }

    /// <summary>Gets or sets a value indicating whether sign-ins cannot be ended.</summary>
    public bool SignInsUnendable { get; set; }

    /// <summary>Gets or sets the users the endpoints use instead of the stand-in; null keeps the stand-in.</summary>
    public IUserConfigurationProvider? RealUsers { get; set; }

    /// <summary>Gets the status of the answer.</summary>
    public int Status { get; private set; }

    /// <summary>Adds a tenant the platform holds.</summary>
    /// <param name="name">The tenant's name in the scenario.</param>
    public void Hold(string name) => _tenants[name] = Guid.CreateVersion7();

    /// <summary>The identity of a tenant the platform holds.</summary>
    /// <param name="name">The tenant's name in the scenario.</param>
    /// <returns>Its identity.</returns>
    public Guid Tenant(string name) => _tenants[name];

    /// <summary>Adds the user.</summary>
    /// <param name="username">The user's username.</param>
    public void Add(string username) => Username = username;

    /// <summary>Sets a user's audience through the endpoint.</summary>
    /// <param name="username">The user.</param>
    /// <param name="tenantId">The tenant given.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task Set(string username, Guid? tenantId, CancellationToken cancellationToken)
    {
        var endpoint = Factory.Create<SetAudience>(Context(), Users(), Tenants());
        await endpoint.HandleAsync(new SetUserAudienceRequest { IdOrName = username, TenantId = tenantId }, cancellationToken);
        Status = endpoint.HttpContext.Response.StatusCode;
    }

    /// <summary>Clears a user's audience through the endpoint.</summary>
    /// <param name="username">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task Clear(string username, CancellationToken cancellationToken)
    {
        var endpoint = Factory.Create<ClearAudience>(Context(), Users());
        await endpoint.HandleAsync(new UserScopedRequest { IdOrName = username }, cancellationToken);
        Status = endpoint.HttpContext.Response.StatusCode;
    }

    private IUserConfigurationProvider Users()
    {
        if (RealUsers is { } real)
            return real;

        var users = new Mock<IUserConfigurationProvider>();
        users.Setup(u => u.Get(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string name, CancellationToken _) =>
        {
            UserReads++;
            return string.Equals(name, Username, StringComparison.Ordinal)
                ? GenericResult<IUserImplementationConfiguration>.Success(
                    new UserImplementationConfiguration { Id = UserId, Username = Username, TenantId = Home, AudienceTenantId = Stored })
                : GenericResult<IUserImplementationConfiguration>.Success(default!);
        });
        users.Setup(u => u.Change(UserId, It.IsAny<Func<IUserImplementationConfiguration, IGenericResult>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Func<IUserImplementationConfiguration, IGenericResult> change, CancellationToken _) =>
            {
                var user = new UserImplementationConfiguration { Id = UserId, Username = Username, TenantId = Home, AudienceTenantId = Stored };
                var changed = change(user);
                if (changed.IsFailure)
                    return changed.ToNewResult<IUserImplementationConfiguration>();

                if (UsersUnwritable)
                    return GenericResult<IUserImplementationConfiguration>.Failure(new GenericMessage("the users store did not take the change"));

                Stored = user.AudienceTenantId;
                StoredAt = DateTimeOffset.UtcNow;
                Stores++;
                return GenericResult<IUserImplementationConfiguration>.Success(user);
            });
        return users.Object;
    }

    private ITenantProvider Tenants()
    {
        var tenants = new Mock<ITenantProvider>();
        tenants.Setup(t => t.GetTenant(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) =>
        {
            TenantReads++;
            return _tenants.ContainsValue(id)
                ? GenericResult<ITenant>.Success(Mock.Of<ITenant>(t => t.Id == id))
                : GenericResult<ITenant>.Success(default!);
        });
        return tenants.Object;
    }

    private Action<DefaultHttpContext> Context()
        => context =>
        {
            List<Claim> claims = [new Claim("sub", Guid.CreateVersion7().ToString())];
            if (ActingIn is { } acting)
                claims.Add(new Claim(ClaimDefinitions.tenantId.Name, acting.ToString()));

            // A tenant's administrator holds the Admin role in the tenant it acts in, and is not the platform's administrator.
            context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
            var roles = new Mock<ISystemRoleConfiguration>();
            roles.SetupGet(r => r.AdminRoleName).Returns("Admin");
            roles.Setup(r => r.IsInRole(It.IsAny<ClaimsPrincipal>(), "Admin")).Returns(HoldsAdminRole);
            roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(PlatformAdministrator);
            var audit = new Mock<IAdministrativeAudit>();
            audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((AdministrativeChangeEntry entry, CancellationToken _) =>
                {
                    if (Unrecordable)
                        return GenericResult.Failure(new GenericMessage("the audit did not take the record"));

                    Recorded.Add(entry);
                    return GenericResult.Success();
                });
            var revocations = new Mock<ITokenRevocationStore>();
            revocations.Setup(r => r.RevokeAll(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid userId, DateTimeOffset cutOff, CancellationToken _) =>
                {
                    if (SignInsUnendable)
                        return GenericResult.Failure(new GenericMessage("the revocation store did not take the cut-off"));

                    Ended.Add((userId, cutOff));
                    return GenericResult.Success();
                });
            context.AddTestServices(services =>
            {
                services.AddSingleton(roles.Object);
                services.AddSingleton(audit.Object);
                services.AddSingleton(revocations.Object);
                services.AddSingleton(new UserAudiencePolicy(OwnTenantAllowed));
            });
        };

    private sealed class SetAudience(IUserConfigurationProvider users, ITenantProvider tenants)
        : SetUserAudienceEndpointBase(users, tenants, NullLogger.Instance);

    private sealed class ClearAudience(IUserConfigurationProvider users)
        : ClearUserAudienceEndpointBase(users, NullLogger.Instance);
}
