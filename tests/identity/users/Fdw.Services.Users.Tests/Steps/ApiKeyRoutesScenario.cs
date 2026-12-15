using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Authorization;
using Fdw.Services.Users.Clients.Models;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Users.Tests.Steps;

/// <summary>
/// What one scenario of ApiKeyRoutes.feature holds (FDW-8372, FDW-9649): the account, its keys and the authorization details it carries, and what
/// the real key routes and the real key kinds answered. The key stores behind the kinds and the store of the keys' details are stand-ins.
/// </summary>
internal sealed class ApiKeyRoutesScenario
{
    private readonly Guid _userId = Guid.CreateVersion7();
    private readonly Guid _agentKeyId = Guid.CreateVersion7();
    private readonly Guid _tokenId = Guid.CreateVersion7();
    private readonly Guid _mintedKeyId = Guid.CreateVersion7();
    private readonly Dictionary<string, Guid> _tenants = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the account's username.</summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>Gets or sets the label of the account's agent key.</summary>
    public string AgentKey { get; set; } = string.Empty;

    /// <summary>Gets or sets the label of the account's token.</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the agent keys cannot be read.</summary>
    public bool AgentKeysUnreadable { get; set; }

    /// <summary>Gets or sets a value indicating whether the tokens cannot be read.</summary>
    public bool TokensUnreadable { get; set; }

    /// <summary>Gets or sets a value indicating whether the store of the keys' details cannot be written.</summary>
    public bool DetailsUnwritable { get; set; }

    /// <summary>Gets the tenants the caller's credential carries a <c>tenant</c> authorization detail for.</summary>
    public List<string> HeldTenants { get; } = [];

    /// <summary>Gets the details stored for each key, by its id; a key with none has no entry.</summary>
    public Dictionary<Guid, IReadOnlyList<AuthorizationDetail>> StoredDetails { get; } = [];

    /// <summary>Gets the agent key store.</summary>
    public Mock<IAgentKeyService> AgentKeys { get; } = new();

    /// <summary>Gets the token store.</summary>
    public Mock<IPersonalAccessTokenService> Tokens { get; } = new();

    /// <summary>Gets the store of the keys' authorization details (FDW-9649).</summary>
    public Mock<IApiKeyAuthorizationDetailStore> Details { get; } = new();

    /// <summary>Gets the keys the list answered; null when it answered none.</summary>
    public List<ApiKeyState>? Listed { get; private set; }

    /// <summary>Gets the key the mint answered; null when it answered none.</summary>
    public ApiKeyIssued? Issued { get; private set; }

    /// <summary>Gets the id of the key a mint makes.</summary>
    public Guid MintedKeyId => _mintedKeyId;

    /// <summary>Gets the status of the answer.</summary>
    public int Status { get; private set; }

    /// <summary>Gets the text of the answer.</summary>
    public string Body { get; private set; } = string.Empty;

    /// <summary>The id of a tenant the scenario states by name; the same name is the same id throughout a scenario.</summary>
    /// <param name="name">The tenant's name in the scenario.</param>
    /// <returns>Its id.</returns>
    public Guid TenantId(string name)
    {
        if (!_tenants.TryGetValue(name, out var id))
        {
            id = Guid.CreateVersion7();
            _tenants[name] = id;
        }

        return id;
    }

    /// <summary>The <c>tenant</c> authorization detail of a tenant the scenario states by name.</summary>
    /// <param name="name">The tenant's name in the scenario.</param>
    /// <returns>The detail.</returns>
    public AuthorizationDetail TenantDetail(string name) => new("tenant", [], [], [], [TenantId(name).ToString("D")], []);

    /// <summary>Records that the account's agent key was given the details of a tenant.</summary>
    /// <param name="tenant">The tenant's name in the scenario.</param>
    public void AgentKeyGiven(string tenant) => StoredDetails[_agentKeyId] = [TenantDetail(tenant)];

    /// <summary>Lists the account's keys.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task List(CancellationToken cancellationToken)
    {
        var endpoint = Factory.Create<ListKeys>(Context(), Users());
        await endpoint.HandleAsync(new UserScopedRequest { IdOrName = Username }, cancellationToken);
        Listed = endpoint.Response;
        Answered(endpoint.HttpContext);
    }

    /// <summary>Mints a key for the account.</summary>
    /// <param name="kind">The kind asked for.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public Task Mint(string kind, CancellationToken cancellationToken) => Mint(kind, null, cancellationToken);

    /// <summary>Mints a key for the account with the authorization details given.</summary>
    /// <param name="kind">The kind asked for.</param>
    /// <param name="details">The requested <c>authorization_details</c> as JSON; null states none.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task Mint(string kind, string? details, CancellationToken cancellationToken)
    {
        var endpoint = Factory.Create<CreateKey>(Context(), Users());
        await endpoint.HandleAsync(
            new CreateApiKeyRequest { IdOrName = Username, Kind = kind, Label = "new", AuthorizationDetails = Element(details) }, cancellationToken);
        Issued = endpoint.Response;
        Answered(endpoint.HttpContext);
    }

    /// <summary>Revokes a key of the account.</summary>
    /// <param name="kind">The kind asked for.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that ends when the request is answered.</returns>
    public async Task Revoke(string kind, CancellationToken cancellationToken)
    {
        var endpoint = Factory.Create<RevokeKey>(Context(), Users());
        await endpoint.HandleAsync(new RevokeApiKeyRequest { IdOrName = Username, Kind = kind, KeyId = Guid.CreateVersion7() }, cancellationToken);
        Answered(endpoint.HttpContext);
    }

    private static JsonElement? Element(string? json)
    {
        if (json is null)
            return null;

        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private void Answered(HttpContext context)
    {
        Status = context.Response.StatusCode;
        context.Response.Body.Position = 0;
        Body = new StreamReader(context.Response.Body).ReadToEnd();
    }

    private IUserConfigurationProvider Users()
    {
        var users = new Mock<IUserConfigurationProvider>();
        users.Setup(u => u.Get(Username, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IUserImplementationConfiguration>.Success(new UserImplementationConfiguration { Id = _userId, Username = Username }));
        return users.Object;
    }

    private Action<DefaultHttpContext> Context()
    {
        AgentKeys.Setup(s => s.ListKeys(_userId, It.IsAny<CancellationToken>())).ReturnsAsync(() => AgentKeysUnreadable
            ? GenericResult<IReadOnlyList<AgentKeySummary>>.Failure(new GenericMessage("the agent keys store did not answer"))
            : GenericResult<IReadOnlyList<AgentKeySummary>>.Success([new AgentKeySummary { KeyId = _agentKeyId, Label = AgentKey }]));
        AgentKeys.Setup(s => s.CreateKey(_userId, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<AgentKeyCreatedResult>.Success(new AgentKeyCreatedResult { KeyId = _mintedKeyId, Label = "new" }));
        AgentKeys.Setup(s => s.DeleteKey(_userId, It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        Tokens.Setup(s => s.ListTokens(_userId, It.IsAny<CancellationToken>())).ReturnsAsync(() => TokensUnreadable
            ? GenericResult<IReadOnlyList<PersonalAccessTokenSummary>>.Failure(new GenericMessage("the tokens store did not answer"))
            : GenericResult<IReadOnlyList<PersonalAccessTokenSummary>>.Success([new PersonalAccessTokenSummary { TokenId = _tokenId, Label = Token }]));

        Details.Setup(s => s.Read(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid keyId, CancellationToken _) => GenericResult<IReadOnlyList<AuthorizationDetail>>.Success(
                StoredDetails.TryGetValue(keyId, out var stored) ? stored : []));
        Details.Setup(s => s.Store(It.IsAny<Guid>(), It.IsAny<IReadOnlyList<AuthorizationDetail>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid keyId, IReadOnlyList<AuthorizationDetail> details, CancellationToken _) =>
            {
                if (DetailsUnwritable)
                    return GenericResult.Failure(new GenericMessage("the details store did not answer"));

                StoredDetails[keyId] = details;
                return GenericResult.Success();
            });

        // The account itself: it manages its own keys and needs no role. Its credential carries the tenant details the scenario gives it, one
        // claim per detail, as a principal read from a token does.
        var claims = new List<Claim> { new("sub", _userId.ToString()) };
        claims.AddRange(AuthorizationDetailClaims.Claims([.. HeldTenants.Select(TenantDetail)]));
        return context =>
        {
            context.Response.Body = new MemoryStream();
            context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
            context.AddTestServices(services =>
            {
                services.AddSingleton(Mock.Of<ISystemRoleConfiguration>());
                services.AddSingleton(AgentKeys.Object);
                services.AddSingleton(Tokens.Object);
                services.AddSingleton(Details.Object);
            });
        };
    }

    private sealed class ListKeys(IUserConfigurationProvider users) : ListApiKeysEndpointBase(NullLogger.Instance, users);

    private sealed class CreateKey(IUserConfigurationProvider users) : CreateApiKeyEndpointBase(NullLogger.Instance, users);

    private sealed class RevokeKey(IUserConfigurationProvider users) : RevokeApiKeyEndpointBase(NullLogger.Instance, users);
}
