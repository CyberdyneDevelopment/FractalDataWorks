using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.SecretManagers.Tests;

/// <summary>
/// FDW-7144: the create and the delete of a secret manager read it first. A read that failed (a cancel, a store that is down) is the read's own failure, answered as it is:
/// a create does not go ahead as though the name were free, and a delete does not answer 404. The provider is the only stand-in, and nothing beyond that one read is asked of it.
/// </summary>
public sealed class SecretManagerFailedReadTests
{
    private sealed class CreateProbe(ISecretManagerConfigurationProvider provider)
        : CreateSecretManagerEndpointBase(provider, NullLogger<CreateSecretManagerEndpointBase>.Instance);

    private sealed class DeleteProbe(ISecretManagerConfigurationProvider provider)
        : DeleteSecretManagerEndpointBase(provider, NullLogger<DeleteSecretManagerEndpointBase>.Instance);

    private static Mock<ISecretManagerConfigurationProvider> Reading(IGenericResult<ISecretManagerImplementationConfiguration> answer)
    {
        var provider = new Mock<ISecretManagerConfigurationProvider>();
        provider.Setup(p => p.Get("main", It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        return provider;
    }

    // A caller who is not a platform administrator (FDW-9246): the delete reads in the caller's own session, so the provider is still the only stand-in that answers.
    private static Action<DefaultHttpContext> TenantCaller() => ctx =>
    {
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "tenant-admin")], "test"));
        var roles = new Mock<ISystemRoleConfiguration>();
        roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(false);
        ctx.AddTestServices(services => services.AddSingleton(roles.Object).AddSingleton<IAuthenticationContextAccessor>(new AuthenticationContextAccessor()));
    };

    private static IGenericResult<ISecretManagerImplementationConfiguration> Failed() =>
        GenericResult<ISecretManagerImplementationConfiguration>.Failure(new GenericMessage("the store is down"));

    [Fact]
    public async Task ACreateWhoseExistenceReadFailedIsAnsweredWithThatFailureAndCreatesNothing()
    {
        var provider = Reading(Failed());
        var endpoint = Factory.Create<CreateProbe>(provider.Object);

        await endpoint.HandleAsync(new CreateSecretManagerRequest { Name = "main", SecretManagerType = "EnvironmentVariable" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(500);
        provider.Verify(p => p.Get("main", It.IsAny<CancellationToken>()), Times.Once);
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ADeleteWhoseExistenceReadFailedIsAnsweredWithThatFailureAndNotAs404()
    {
        var provider = Reading(Failed());
        var endpoint = Factory.Create<DeleteProbe>(TenantCaller(), provider.Object);

        await endpoint.HandleAsync(new DeleteSecretManagerRequest { Name = "main" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(500);
        provider.Verify(p => p.Get("main", It.IsAny<CancellationToken>()), Times.Once);
        provider.VerifyNoOtherCalls();
    }

    // Release-Supervisor, DR-12776: a cancelled read (on internal, a failure carrying the data gateway's cancel message ABSTRACTIONS6-90001) is answered as
    // that failure: the create makes nothing and the delete deletes nothing and does not answer 404.
    private static IGenericResult<ISecretManagerImplementationConfiguration> Cancelled() =>
        GenericResult<ISecretManagerImplementationConfiguration>.Failure(new GenericMessage(MessageSeverity.Debug, "the read was cancelled", "ABSTRACTIONS6-90001"));

    [Fact]
    public async Task ACreateWhoseExistenceReadWasCancelledCreatesNothing()
    {
        var provider = Reading(Cancelled());
        var endpoint = Factory.Create<CreateProbe>(provider.Object);

        await endpoint.HandleAsync(new CreateSecretManagerRequest { Name = "main", SecretManagerType = "EnvironmentVariable" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(500);
        provider.Verify(p => p.Get("main", It.IsAny<CancellationToken>()), Times.Once);
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ADeleteWhoseExistenceReadWasCancelledDeletesNothingAndIsNotA404()
    {
        var provider = Reading(Cancelled());
        var endpoint = Factory.Create<DeleteProbe>(TenantCaller(), provider.Object);

        await endpoint.HandleAsync(new DeleteSecretManagerRequest { Name = "main" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(500);
        provider.Verify(p => p.Get("main", It.IsAny<CancellationToken>()), Times.Once);
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ADeleteOfANameNothingHoldsIsStill404AndDeletesNothing()
    {
        var provider = Reading(GenericResult<ISecretManagerImplementationConfiguration>.Success(null!));
        var endpoint = Factory.Create<DeleteProbe>(TenantCaller(), provider.Object);

        await endpoint.HandleAsync(new DeleteSecretManagerRequest { Name = "main" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(404);
        provider.Verify(p => p.Get("main", It.IsAny<CancellationToken>()), Times.Once);
        provider.VerifyNoOtherCalls();
    }
}
