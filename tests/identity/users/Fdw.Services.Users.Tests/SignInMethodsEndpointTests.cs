using System;
using System.IO;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.ExternalIdentityProviders.Binding;
using Fdw.Services.Users.Abstractions;
using Fdw.Services.Users.Clients.Models;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Endpoints;
using Fdw.Services.Users.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Users.Tests;

/// <summary>The route that lists how an account signs in answers a failed read of its external identities, and not an empty list (FDW-10709).</summary>
[Trait("Category", "Security")]
public sealed class SignInMethodsEndpointTests
{
    private static readonly Guid Account = new("7e7e7e7e-0000-0000-0000-000000000002");

    private sealed class SignInMethods(UserConfigurationProvider users, IUserCredentialService credentials, IExternalIdentityConfigurationProvider identities)
        : GetSignInMethodsEndpointBase(NullLogger<GetSignInMethodsEndpointBase>.Instance, users, credentials, identities);

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ExternalIdentitiesThatCannotBeReadAreTheAnswersFailure()
    {
        var store = ConfigurationStore.Users(new UserImplementationConfiguration
        {
            Id = Account, Username = "vendor", IsActive = true, IsCurrent = true, CreatedAt = DateTimeOffset.UtcNow,
        });
        var credentials = new Mock<IUserCredentialService>();
        credentials.Setup(c => c.HasCredential(Account, "Password", It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Succeeded(false));
        var identities = new Mock<IExternalIdentityConfigurationProvider>();
        identities.Setup(i => i.Find(It.IsAny<Func<ExternalIdentityConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "the bindings did not answer", "TEST-71000", "Test")));
        var roles = new Mock<ISystemRoleConfiguration>();
        roles.Setup(r => r.IsPlatformAdmin(It.IsAny<ClaimsPrincipal>())).Returns(true);
        roles.SetupGet(r => r.AdminRoleName).Returns("Admin");
        var admission = new Mock<ISignInMethodAdmission>();
        admission.Setup(a => a.MayUse(Account, "pwd", It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Succeeded(true));
        var issuers = new Mock<IExternalIssuerCatalog>();
        issuers.Setup(i => i.Read(It.IsAny<CancellationToken>())).ReturnsAsync(Result<ExternalIssuerSet>.Succeeded(new ExternalIssuerSet([], true)));
        var endpoint = Factory.Create<SignInMethods>(
            ctx =>
            {
                ctx.Response.Body = new MemoryStream();
                ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", Guid.NewGuid().ToString())], "test"));
                ctx.AddTestServices(s => s.AddSingleton(roles.Object).AddSingleton(admission.Object).AddSingleton(issuers.Object));
            },
            store.Provider, credentials.Object, identities.Object);

        await endpoint.HandleAsync(new UserScopedRequest { IdOrName = Account.ToString() }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(502);
    }
}
