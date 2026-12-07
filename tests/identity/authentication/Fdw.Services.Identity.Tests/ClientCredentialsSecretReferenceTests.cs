using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.Identity.ClientCredentials;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.SecretManagers;
using Fdw.Services.SecretManagers.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Identity.Tests;

/// <summary>
/// FDW-9223, FDW-9226: a client-credentials identity reads its client secret only for a secret reference a platform administrator stated.
/// </summary>
public class ClientCredentialsSecretReferenceTests
{
    private sealed class CountingHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private static ClientCredentialsConfiguration Identity(Guid? statedBy) => new()
    {
        Name = "partner",
        Issuer = "https://login.example.dev/application/o/etl/",
        TokenEndpoint = "https://login.example.dev/application/o/token/",
        ClientId = "partner-client",
        SecretManagerName = "Main",
        SecretKeyName = "partner-secret",
        SecretReferenceStatedBy = statedBy,
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnIdentityWhoseSecretReferenceNoPlatformAdministratorStatedReadsNoSecretAndPostsNothing()
    {
        var handler = new CountingHandler();
        var secretManagers = new Mock<ISecretManagerProvider>();
        var service = new ClientCredentialsIdentityService(
            NullLogger<ClientCredentialsIdentityService>.Instance, Identity(statedBy: null), new OAuth2TokenEndpointClient(new HttpClient(handler)), secretManagers.Object, new AuthenticationContextAccessor());

        var result = await service.Acquire(new IdentityTokenRequest("api://partner"), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Code?.Name.ShouldBe("SecretReferenceNotAttested");
        handler.Calls.ShouldBe(0);
        secretManagers.Verify(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnIdentityWhoseSecretReferenceAPlatformAdministratorStatedAsksTheSecretManagerForTheSecret()
    {
        var handler = new CountingHandler();
        var secretManagers = new Mock<ISecretManagerProvider>();
        secretManagers.Setup(p => p.Get("Main", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ISecretManager>.Failure(Mock.Of<Fdw.Messages.IGenericMessage>()));
        var service = new ClientCredentialsIdentityService(
            NullLogger<ClientCredentialsIdentityService>.Instance,
            Identity(Guid.Parse("aaaaaaaa-1111-4222-8333-444444444444")),
            new OAuth2TokenEndpointClient(new HttpClient(handler)),
            secretManagers.Object,
            new AuthenticationContextAccessor());

        await service.Acquire(new IdentityTokenRequest("api://partner"), TestContext.Current.CancellationToken);

        secretManagers.Verify(p => p.Get("Main", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheSecretManagerAStatedReferenceNamesIsLookedUpInThePlatformsScope()
    {
        var accessor = new AuthenticationContextAccessor();
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.IsSystemContext).Returns(false);
        accessor.Current = caller.Object;
        var sawSystem = false;
        var sawSystemOnRead = false;
        var manager = new Mock<ISecretManager>();
        manager.Setup(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()))
            .Callback(() => sawSystemOnRead = accessor.Current?.IsSystemContext ?? false)
            .ReturnsAsync(GenericResult<SecretValue>.Success(new SecretValue("client-secret", "the-secret")));
        var secretManagers = new Mock<ISecretManagerProvider>();
        secretManagers.Setup(p => p.Get("Main", It.IsAny<CancellationToken>()))
            .Callback(() => sawSystem = accessor.Current?.IsSystemContext ?? false)
            .ReturnsAsync(GenericResult<ISecretManager>.Success(manager.Object));
        var service = new ClientCredentialsIdentityService(
            NullLogger<ClientCredentialsIdentityService>.Instance,
            Identity(Guid.Parse("aaaaaaaa-1111-4222-8333-444444444444")),
            new OAuth2TokenEndpointClient(new HttpClient(new CountingHandler())),
            secretManagers.Object,
            accessor);

        await service.Acquire(new IdentityTokenRequest("api://partner"), TestContext.Current.CancellationToken);

        sawSystem.ShouldBeTrue("the lookup of the stated reference's manager runs in the platform's scope");
        sawSystemOnRead.ShouldBeTrue("the read of the stated reference's secret runs in the platform's scope");
        accessor.Current.ShouldBeSameAs(caller.Object);
    }
}
