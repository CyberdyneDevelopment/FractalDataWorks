using System.Security.Claims;
using Fdw.Services.Authentication.Abstractions.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Descriptions.Abstractions;

namespace Fdw.Services.SecretManagers.Tests;

/// <summary>
/// FDW-6830: the secret manager endpoints answer a cancelled read or write as the HTTP cancel (499), never as the not-found or the failure a cancel used to
/// be read as.
/// </summary>
public sealed class SecretManagerEndpointCancelTests
{
    private const int CancelledStatus = 499;
    private const string ManagerName = "vault";
    private static readonly Guid ManagerId = Guid.Parse("cccccccc-0000-0000-0000-0000000000c1");

    private static Result Cancelled() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static Mock<ISecretManagerConfigurationProvider> ProviderWhoseReadIsCancelled()
    {
        var provider = new Mock<ISecretManagerConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get(ManagerName, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<ISecretManagerImplementationConfiguration>());
        return provider;
    }

    private sealed class CreateSecretManager(ISecretManagerConfigurationProvider provider)
        : CreateSecretManagerEndpointBase(provider, NullLogger<CreateSecretManagerEndpointBase>.Instance)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private sealed class UpdateSecretManager(ISecretManagerConfigurationProvider provider)
        : UpdateSecretManagerEndpointBase(provider, NullLogger<UpdateSecretManagerEndpointBase>.Instance)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private sealed class DeleteSecretManager(ISecretManagerConfigurationProvider provider)
        : DeleteSecretManagerEndpointBase(provider, NullLogger<DeleteSecretManagerEndpointBase>.Instance)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    private sealed class GetSecretManager(ISecretManagerConfigurationProvider provider)
        : GetSecretManagerEndpointBase(provider, new Mock<IDescriptionReader>(MockBehavior.Strict).Object, NullLogger<GetSecretManagerEndpointBase>.Instance)
    {
        protected override void ConfigureEndpoint()
        {
        }
    }

    // A caller who is not a platform administrator (FDW-9246): a read, update or delete of a manager reads in the caller's own session, so the
    // endpoint takes the accessor and the role check; the provider is still the only stand-in that answers.
    private static Action<DefaultHttpContext> TenantCaller() => ctx =>
    {
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "tenant-admin")], "test"));
        var roles = new Mock<ISystemRoleConfiguration>();
        roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(false);
        ctx.AddTestServices(services => services.AddSingleton(roles.Object).AddSingleton<IAuthenticationContextAccessor>(new AuthenticationContextAccessor()));
    };

    [Fact]
    public async Task CreatingASecretManagerWhoseExistenceReadWasCancelledAnswersCancelled()
    {
        var endpoint = Factory.Create<CreateSecretManager>(ProviderWhoseReadIsCancelled().Object);

        await endpoint.HandleAsync(new CreateSecretManagerRequest { Name = ManagerName, SecretManagerType = "Synthetic" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    [Fact]
    public async Task UpdatingASecretManagerWhoseReadWasCancelledAnswersCancelled()
    {
        var endpoint = Factory.Create<UpdateSecretManager>(TenantCaller(), ProviderWhoseReadIsCancelled().Object);

        await endpoint.HandleAsync(new UpdateSecretManagerRequest { Name = ManagerName }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    [Fact]
    public async Task DeletingASecretManagerWhoseReadWasCancelledAnswersCancelled()
    {
        var endpoint = Factory.Create<DeleteSecretManager>(TenantCaller(), ProviderWhoseReadIsCancelled().Object);

        await endpoint.HandleAsync(new DeleteSecretManagerRequest { Name = ManagerName }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    [Fact]
    public async Task DeletingASecretManagerWhoseDeleteWasCancelledAnswersCancelled()
    {
        var found = new Mock<ISecretManagerImplementationConfiguration>();
        found.SetupGet(m => m.Id).Returns(ManagerId);
        var provider = new Mock<ISecretManagerConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get(ManagerName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ISecretManagerImplementationConfiguration>.Succeeded(found.Object));
        provider.Setup(p => p.Delete(ManagerId, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());
        var endpoint = Factory.Create<DeleteSecretManager>(TenantCaller(), provider.Object);

        await endpoint.HandleAsync(new DeleteSecretManagerRequest { Name = ManagerName }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    [Fact]
    public async Task GettingASecretManagerWhoseReadWasCancelledAnswersCancelled()
    {
        var endpoint = Factory.Create<GetSecretManager>(TenantCaller(), ProviderWhoseReadIsCancelled().Object);

        await endpoint.HandleAsync(new GetSecretManagerRequest { Name = ManagerName }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    // FDW-10707: a read that failed is answered with its own failure, never as "not found".
    private static Mock<ISecretManagerConfigurationProvider> ProviderWhoseReadFails()
    {
        var provider = new Mock<ISecretManagerConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get(ManagerName, It.IsAny<CancellationToken>())).ReturnsAsync(Failure.From(UnstatedFailure.Message()));
        return provider;
    }

    [Fact]
    public async Task GettingASecretManagerWhoseReadFailedAnswersTheFailure()
    {
        var endpoint = Factory.Create<GetSecretManager>(TenantCaller(), ProviderWhoseReadFails().Object);

        await endpoint.HandleAsync(new GetSecretManagerRequest { Name = ManagerName }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(500);
    }

    [Fact]
    public async Task UpdatingASecretManagerWhoseReadFailedAnswersTheFailure()
    {
        var endpoint = Factory.Create<UpdateSecretManager>(TenantCaller(), ProviderWhoseReadFails().Object);

        await endpoint.HandleAsync(new UpdateSecretManagerRequest { Name = ManagerName }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(500);
    }

    // A read that succeeds with no value: HasSucceeded is true and the value is null, and that alone is "not found".
    private static Mock<ISecretManagerConfigurationProvider> ProviderWhoseReadFindsNothing()
    {
        var provider = new Mock<ISecretManagerConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get(ManagerName, It.IsAny<CancellationToken>())).ReturnsAsync(Result<ISecretManagerImplementationConfiguration>.NoValue());
        return provider;
    }

    [Fact]
    public async Task GettingASecretManagerThatIsNotThereAnswersNotFound()
    {
        var endpoint = Factory.Create<GetSecretManager>(TenantCaller(), ProviderWhoseReadFindsNothing().Object);

        await endpoint.HandleAsync(new GetSecretManagerRequest { Name = ManagerName }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(404);
    }

    [Fact]
    public async Task UpdatingASecretManagerThatIsNotThereAnswersNotFound()
    {
        var endpoint = Factory.Create<UpdateSecretManager>(TenantCaller(), ProviderWhoseReadFindsNothing().Object);

        await endpoint.HandleAsync(new UpdateSecretManagerRequest { Name = ManagerName }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(404);
    }
}
