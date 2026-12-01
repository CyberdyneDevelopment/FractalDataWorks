using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Users.Tests.Steps;

/// <summary>
/// What one scenario of ApiKeyRoutes.feature holds (FDW-8372): the account and its keys, and what the real key routes and the real key kinds
/// answered. The key stores behind the kinds are stand-ins.
/// </summary>
internal sealed class ApiKeyRoutesScenario
{
    private readonly Guid _userId = Guid.CreateVersion7();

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

    /// <summary>Gets the agent key store.</summary>
    public Mock<IAgentKeyService> AgentKeys { get; } = new();

    /// <summary>Gets the token store.</summary>
    public Mock<IPersonalAccessTokenService> Tokens { get; } = new();

    /// <summary>Gets the keys the list answered; null when it answered none.</summary>
    public List<ApiKeyState>? Listed { get; private set; }

    /// <summary>Gets the status of the answer.</summary>
    public int Status { get; private set; }

    /// <summary>Gets the text of the answer.</summary>
    public string Body { get; private set; } = string.Empty;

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
    public async Task Mint(string kind, CancellationToken cancellationToken)
    {
        var endpoint = Factory.Create<CreateKey>(Context(), Users());
        await endpoint.HandleAsync(new CreateApiKeyRequest { IdOrName = Username, Kind = kind, Label = "new" }, cancellationToken);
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
            : GenericResult<IReadOnlyList<AgentKeySummary>>.Success([new AgentKeySummary { KeyId = Guid.CreateVersion7(), Label = AgentKey }]));
        AgentKeys.Setup(s => s.CreateKey(_userId, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<AgentKeyCreatedResult>.Success(new AgentKeyCreatedResult { KeyId = Guid.CreateVersion7(), Label = "new" }));
        Tokens.Setup(s => s.ListTokens(_userId, It.IsAny<CancellationToken>())).ReturnsAsync(() => TokensUnreadable
            ? GenericResult<IReadOnlyList<PersonalAccessTokenSummary>>.Failure(new GenericMessage("the tokens store did not answer"))
            : GenericResult<IReadOnlyList<PersonalAccessTokenSummary>>.Success([new PersonalAccessTokenSummary { TokenId = Guid.CreateVersion7(), Label = Token }]));

        // The account itself: it manages its own keys and needs no role.
        return context =>
        {
            context.Response.Body = new MemoryStream();
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", _userId.ToString())], "test"));
            context.AddTestServices(services =>
            {
                services.AddSingleton(Mock.Of<ISystemRoleConfiguration>());
                services.AddSingleton(AgentKeys.Object);
                services.AddSingleton(Tokens.Object);
            });
        };
    }

    private sealed class ListKeys(IUserConfigurationProvider users) : ListApiKeysEndpointBase(NullLogger.Instance, users);

    private sealed class CreateKey(IUserConfigurationProvider users) : CreateApiKeyEndpointBase(NullLogger.Instance, users);

    private sealed class RevokeKey(IUserConfigurationProvider users) : RevokeApiKeyEndpointBase(NullLogger.Instance, users);
}
