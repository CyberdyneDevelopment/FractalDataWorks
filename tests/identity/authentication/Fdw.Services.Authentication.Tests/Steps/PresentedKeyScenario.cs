using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Authorization;
using Fdw.Services.Authentication.Validation;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>
/// What one scenario of ApiKeyKinds.feature, KeyAudience.feature or KeyAuthorizationDetails.feature holds (FDW-8372, FDW-8366, FDW-9649): the
/// user, the keys and their stored authorization details, and what the real handler made of the key a request presented. The stores behind the
/// handler are stand-ins; the key kinds are the real ones.
/// </summary>
internal sealed class PresentedKeyScenario
{
    /// <summary>The format agent keys have.</summary>
    public const string AgentKeyFormat = "fdx_agent_";

    private readonly Dictionary<string, Guid> _tenants = new(StringComparer.Ordinal);
    // A plain property, not the real accessor: that one is an AsyncLocal, so what the handler sets never reaches a later step, and
    // no caller would be seen there even if the handler left the system's in place.
    private readonly IAuthenticationContextAccessor _accessor =
        new Mock<IAuthenticationContextAccessor>().SetupProperty(accessor => accessor.Current).Object;

    /// <summary>Gets the id of the user's agent key.</summary>
    public Guid AgentKeyId { get; } = Guid.CreateVersion7();

    /// <summary>Gets the id of the user's personal access token.</summary>
    public Guid TokenId { get; } = Guid.CreateVersion7();

    /// <summary>Gets or sets a value indicating whether the keys' rows say they were created with authorization details (FDW-9649).</summary>
    public bool StatesDetails { get; set; }

    /// <summary>Gets the tenants of the <c>tenant</c> authorization details stored for both keys; none stored when empty.</summary>
    public List<string> StoredTenants { get; } = [];

    /// <summary>Gets the sources of authorization details the host registered (FDW-9715); none registered when empty.</summary>
    public List<IAuthorizationDetailSource> Sources { get; } = [];

    /// <summary>Gets the user who owns the keys.</summary>
    public Guid UserId { get; } = Guid.CreateVersion7();

    /// <summary>Gets the tenant the user acts in.</summary>
    public Guid OwnTenant { get; } = Guid.CreateVersion7();

    /// <summary>Gets the permissions the user holds.</summary>
    public List<string> Permissions { get; } = [];

    /// <summary>Gets or sets the tenant the user states as its audience; null when it states none.</summary>
    public Guid? Audience { get; set; }

    /// <summary>Gets or sets a value indicating whether the users cannot be read.</summary>
    public bool UsersUnreadable { get; set; }

    /// <summary>Gets or sets a value indicating whether the user is disabled.</summary>
    public bool UserDisabled { get; set; }

    /// <summary>Gets or sets a value indicating whether the tenant the user acts in is inactive.</summary>
    public bool TenantInactive { get; set; }

    /// <summary>Gets or sets the label of the user's agent key.</summary>
    public string AgentLabel { get; set; } = string.Empty;

    /// <summary>Gets or sets the format personal access tokens have.</summary>
    public string TokenFormat { get; set; } = "fdx_prod_";

    /// <summary>Gets the agent key store.</summary>
    public Mock<IAgentKeyService> AgentKeys { get; } = new(MockBehavior.Strict);

    /// <summary>Gets the personal access token store.</summary>
    public Mock<IPersonalAccessTokenService> Tokens { get; } = new(MockBehavior.Strict);

    /// <summary>Gets what the handler logged.</summary>
    public LoggedEvents Logged { get; } = new();

    /// <summary>Gets what the handler answered.</summary>
    public AuthenticateResult? Result { get; private set; }

    /// <summary>Gets the status of the answer to a refused request.</summary>
    public int Status { get; private set; }

    /// <summary>Gets a value indicating whether the owner was read in the system's own context; null when it was not read.</summary>
    public bool? ReadAsSystem { get; private set; }

    /// <summary>
    /// Gets, for each read the handler made before the request had a caller (the tenant, the service's own row, the owner), whether it ran in
    /// the system's own context (FDW-8858). A read that is not listed was not made.
    /// </summary>
    public Dictionary<string, bool> ReadsBeforeSignIn { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the caller in place after the request was authenticated.</summary>
    public IAuthenticationContext? CallerAfter => _accessor.Current;

    /// <summary>The tenant of this name, the same one each time it is asked for.</summary>
    /// <param name="name">The tenant's name in the scenario.</param>
    /// <returns>Its identity.</returns>
    public Guid Tenant(string name)
        => _tenants.TryGetValue(name, out var known) ? known : _tenants[name] = Guid.CreateVersion7();

    /// <summary>Presents a key to the handler, and challenges the request when the handler refuses it, as the host does.</summary>
    /// <param name="key">The raw key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task Present(string key, CancellationToken cancellationToken)
    {
        AgentKeys.Setup(s => s.IsAgentKey(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string raw, CancellationToken _) => Result<bool>.Succeeded(raw.StartsWith(AgentKeyFormat, StringComparison.Ordinal)));
        AgentKeys.Setup(s => s.ValidateKey(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<AgentKeyValidationResult>.Succeeded(new AgentKeyValidationResult
                {
                    IsValid = true, UserId = UserId, KeyId = AgentKeyId, AgentKeyId = 7, Label = AgentLabel, StatesAuthorizationDetails = StatesDetails,
                }));
        Tokens.Setup(s => s.IsPersonalAccessToken(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string raw, CancellationToken _) => Result<bool>.Succeeded(raw.StartsWith(TokenFormat, StringComparison.Ordinal)));
        Tokens.Setup(s => s.ValidateToken(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PersonalAccessTokenValidationResult>.Succeeded(new PersonalAccessTokenValidationResult { IsValid = true, UserId = UserId, TokenId = TokenId, StatesAuthorizationDetails = StatesDetails }));

        var configuration = new Mock<IAuthenticationServiceConfigurationProvider>();
        configuration.Setup(c => c.Get("ApiKey", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                Read("the service's own row");
                return Result<IAuthenticationServiceImplementationConfiguration>.Succeeded(new ApiKeyAuthenticationConfiguration { Name = "ApiKey", Enabled = true });
            });
        var permissions = new Mock<IUserPermissions>();
        permissions.Setup(p => p.Get(UserId.ToString(), OwnTenant, It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<EffectiveAuthorization>.Succeeded(new EffectiveAuthorization(Permissions, Array.Empty<string>(), validUntil: null)));

        var context = new DefaultHttpContext { RequestServices = Services(), RequestAborted = cancellationToken };
        context.Request.Headers.Authorization = $"Bearer {key}";
        var handler = new ApiKeyAuthenticationHandler(permissions.Object, configuration.Object, Logged);
        await handler.InitializeAsync(new AuthenticationScheme("Fdw.ApiKey.ApiKey", null, typeof(ApiKeyAuthenticationHandler)), context);

        Result = await handler.AuthenticateAsync();
        if (!Result.Succeeded)
        {
            await handler.ChallengeAsync(null);
        }

        Status = context.Response.StatusCode;
    }

    /// <summary>The values the signed-in request carries of a claim.</summary>
    /// <param name="type">The claim's type.</param>
    /// <returns>Its values; none when the request is not signed in or carries none.</returns>
    public IReadOnlyList<string> Carried(string type)
        => Result?.Principal is { } principal ? [.. principal.FindAll(type).Select(claim => claim.Value)] : [];

    /// <summary>The tenant the signed-in request serves, read from its tenant authorization detail; none when it serves none.</summary>
    /// <returns>The tenant, or none.</returns>
    public Guid? Served()
    {
        var served = ServedTenant.Of(Result.ShouldNotBeNull().Principal.ShouldNotBeNull(), NullLogger<PresentedKeyScenario>.Instance);
        // A principal that serves no tenant answers a None, which HasSucceeded passes with no value; a refusal fails here.
        served.IsFailure.ShouldBeFalse(served.CurrentMessage);
        return served.ShouldHaveSucceeded();
    }

    // The details stored for the user's two keys: the scenario's tenants, the same for either key; none when it states none.
    private IApiKeyAuthorizationDetailStore Details()
    {
        var store = new Mock<IApiKeyAuthorizationDetailStore>();
        store.Setup(s => s.Read(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid keyId, CancellationToken _) =>
            {
                IReadOnlyList<AuthorizationDetail> stored = keyId == AgentKeyId || keyId == TokenId
                    ? [.. StoredTenants.Select(name => new AuthorizationDetail("tenant", [], [], [], [Tenant(name).ToString()], []))]
                    : [];
                return Result<IReadOnlyList<AuthorizationDetail>>.Succeeded(stored);
            });
        return store.Object;
    }

    private void Read(string what) => ReadsBeforeSignIn[what] = _accessor.Current is { IsSystemContext: true };

    private ServiceProvider Services()
    {
        var users = new Mock<IUserConfigurationProvider>();
        users.Setup(u => u.Get(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(() =>
        {
            ReadAsSystem = _accessor.Current is { IsSystemContext: true };
            Read("the owner");
            return UsersUnreadable
                ? Failure.From(new GenericMessage("the users store did not answer"))
                : Result<IUserImplementationConfiguration>.Succeeded(new UserImplementationConfiguration { Id = UserId, IsActive = !UserDisabled, AudienceTenantId = Audience });
        });

        var resolver = new Mock<ITenantResolver>();
        resolver.Setup(r => r.TenantFor(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(OwnTenant));
        var tenant = new Mock<ITenant>();
        tenant.SetupGet(t => t.Id).Returns(OwnTenant);
        tenant.SetupGet(t => t.IsGlobal).Returns(false);
        tenant.SetupGet(t => t.IsActive).Returns(!TenantInactive);
        var tenants = new Mock<ITenantProvider>();
        tenants.Setup(p => p.Get(OwnTenant, It.IsAny<CancellationToken>())).ReturnsAsync(() =>
        {
            Read("the tenant");
            return Result<ITenant>.Succeeded(tenant.Object);
        });

        var registered = new ServiceCollection();
        foreach (var source in Sources)
        {
            registered.AddSingleton(source);
        }

        return registered
            .AddSingleton(AgentKeys.Object)
            .AddSingleton(Tokens.Object)
            .AddSingleton(Details())
            .AddSingleton(users.Object)
            .AddSingleton(resolver.Object)
            .AddSingleton(tenants.Object)
            .AddSingleton(_accessor)
            .BuildServiceProvider();
    }
}
