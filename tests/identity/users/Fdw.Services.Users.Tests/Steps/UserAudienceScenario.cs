using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.SignIns;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users.Abstractions;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;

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

    /// <summary>Gets the code of the last failure answered; null when the answer states none.</summary>
    public string? AnswerCode { get; private set; }

    /// <summary>Gets the detail of the last failure answered; null when the answer states none.</summary>
    public string? AnswerDetail { get; private set; }

    /// <summary>Gets or sets a value indicating whether a cache holds an older copy of the user, with no audience (FDW-8531).</summary>
    public bool OlderCopyCached { get; set; }

    /// <summary>Gets or sets a value indicating whether the caller may not read the user's account.</summary>
    public bool AccountForbidden { get; set; }

    /// <summary>Gets or sets a value indicating whether the user is removed between the read of the user and the read of the account.</summary>
    public bool RemovedBeforeAccountRead { get; set; }

    /// <summary>Gets the number of times a user's account was read from the store.</summary>
    public int AccountReads { get; private set; }

    /// <summary>Gets the body of the answer to a read, as it was sent.</summary>
    public string AnswerBody { get; private set; } = string.Empty;

    /// <summary>Gets the row the list answered; null when none was listed.</summary>
    public UserResponse? ListedRow { get; private set; }

    /// <summary>Reads one user through the endpoint.</summary>
    /// <param name="username">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task Read(string username, CancellationToken cancellationToken)
    {
        using var body = new System.IO.MemoryStream();
        var context = Context();
        var endpoint = Factory.Create<ReadUser>(
            http =>
            {
                context(http);
                http.Response.Body = body;
            },
            Users(),
            SignIns());
        await endpoint.HandleAsync(new UserScopedRequest { IdOrName = username }, cancellationToken);
        Status = endpoint.HttpContext.Response.StatusCode;
        AnswerBody = System.Text.Encoding.UTF8.GetString(body.ToArray());
    }

    /// <summary>Makes the list's row of the user.</summary>
    /// <param name="username">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the row is made.</returns>
    public async Task List(string username, CancellationToken cancellationToken)
    {
        username.ShouldBe(Username);
        var endpoint = new ListedUsers(Users(), SignIns());
        var row = await endpoint.Row(DomainRow(), cancellationToken);
        row.IsSuccess.ShouldBeTrue(row.CurrentMessage);
        ListedRow = row.Value;
    }

    private UserDomainConfiguration DomainRow() => new() { Id = UserId, Name = Username };

    private async IAsyncEnumerable<UserDomainConfiguration> DomainRows()
    {
        await Task.CompletedTask;
        yield return DomainRow();
    }

    private static ISignInLog SignIns()
    {
        var signIns = new Mock<ISignInLog>();
        signIns.Setup(s => s.LastSignIns(It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, DateTimeOffset>>.Success(new Dictionary<Guid, DateTimeOffset>()));
        return signIns.Object;
    }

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
        Answered(endpoint.HttpContext.Response);
    }

    /// <summary>Clears a user's audience through the endpoint.</summary>
    /// <param name="username">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task Clear(string username, CancellationToken cancellationToken)
    {
        var endpoint = Factory.Create<ClearAudience>(Context(), Users());
        await endpoint.HandleAsync(new UserScopedRequest { IdOrName = username }, cancellationToken);
        Answered(endpoint.HttpContext.Response);
    }

    // The status, and for a failure the code and detail of the problem the caller is sent.
    private void Answered(HttpResponse response)
    {
        Status = response.StatusCode;
        AnswerCode = null;
        AnswerDetail = null;
        var body = ((MemoryStream)response.Body).ToArray();
        if (Status < StatusCodes.Status400BadRequest || body.Length == 0)
            return;

        using var problem = JsonDocument.Parse(body);
        AnswerCode = problem.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
        AnswerDetail = problem.RootElement.TryGetProperty("detail", out var detail) ? detail.GetString() : null;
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
        users.Setup(u => u.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<ConfigurationPage<UserDomainConfiguration>>.Success(
                new ConfigurationPage<UserDomainConfiguration>(0, 1, false, _ => DomainRows())));
        users.Setup(u => u.Get(UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IUserImplementationConfiguration>.Success(
                new UserImplementationConfiguration { Id = UserId, Username = Username, TenantId = Home, AudienceTenantId = OlderCopyCached ? null : Stored }));
        users.Setup(u => u.GetUncached(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(() =>
        {
            AccountReads++;
            if (AccountForbidden)
                return GenericResult<IUserImplementationConfiguration>.Failure(UserEndpointLog.UserAudienceForbidden(NullLogger.Instance, Username));

            return GenericResult<IUserImplementationConfiguration>.Success(RemovedBeforeAccountRead
                ? default!
                : new UserImplementationConfiguration { Id = UserId, Username = Username, TenantId = Home, AudienceTenantId = Stored });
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
            context.Response.Body = new MemoryStream();
            var roles = new Mock<ISystemRoleConfiguration>();
            roles.SetupGet(r => r.AdminRoleName).Returns("Admin");
            roles.Setup(r => r.IsInRole(It.IsAny<ClaimsPrincipal>(), "Admin")).Returns(HoldsAdminRole);
            roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(PlatformAdministrator);
            var audit = new Mock<IAdministrativeAudit>();
            audit.Setup(a => a.Record(It.IsAny<AdministrativeChangeEntry>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((AdministrativeChangeEntry entry, CancellationToken _) =>
                {
                    if (Unrecordable)
                        return GenericResult.Failure(new GenericMessage(MessageSeverity.Error, "the audit did not take the record", "OPERATIONS-72700"));

                    Recorded.Add(entry);
                    return GenericResult.Success();
                });
            var revocations = new Mock<ITokenRevocationStore>();
            revocations.Setup(r => r.RevokeAll(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid userId, DateTimeOffset cutOff, CancellationToken _) =>
                {
                    if (SignInsUnendable)
                        return GenericResult.Failure(new GenericMessage(MessageSeverity.Error, "the revocation store did not take the cut-off", "TOKENMANAGER-91207"));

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

    private sealed class ReadUser(IUserConfigurationProvider users, ISignInLog signIns)
        : GetUserEndpointBase(NullLogger.Instance, users, signIns)
    {
        protected override void ConfigureEndpoint()
        {
        }

        protected override UserResponse MapToResponse(UserDomainConfiguration user)
            => new() { Id = user.Id, Name = user.Name, Username = user.Name };
    }

    private sealed class ListedUsers(IUserConfigurationProvider users, ISignInLog signIns)
        : ListUsersEndpointBase(NullLogger.Instance, users, signIns)
    {
        public Task<IGenericResult<UserResponse>> Row(UserDomainConfiguration user, CancellationToken cancellationToken)
            => ToSummary(user, cancellationToken);

        protected override UserResponse MapToResponse(UserDomainConfiguration user)
            => new() { Id = user.Id, Name = user.Name, Username = user.Name };
    }
}
