using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.TokenManagers;
using Fdw.Services.TokenManagers.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.TokenManagers;

/// <summary>
/// FDW-6830: the issuer and the signing key are resolved from the token manager rows on first use. When that read is cancelled the caller of
/// <see cref="ITokenIssuer"/> or <see cref="ISigningCredentialProvider"/> gets the cancel whole, never "headers unreadable".
/// </summary>
/// <remarks>
/// The resolver is internal, so the test goes in by the two services the domain registers for it, exactly as a host does through
/// <see cref="TokenManagerTypes.Register"/>, with the one provider the resolver reads replaced by a stand-in.
/// </remarks>
public sealed class JwtIssuanceResolverCancelTests
{
    private static ServiceProvider HostWhoseTokenManagerReadIsCancelled()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        var registered = TokenManagerTypes.Register(builder);
        registered.HasSucceeded(out _).ShouldBeTrue();

        // Why registered after the domain's own registration: the last registration of a service is the one the container hands out.
        var tokenManagers = new Mock<ITokenManagerConfigurationProvider>(MockBehavior.Strict);
        tokenManagers.Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IReadOnlyList<ITokenManagerImplementationConfiguration>>());
        builder.Services.AddSingleton(tokenManagers.Object);
        return builder.Services.BuildServiceProvider();
    }

    [Fact]
    public async Task IssuingATokenWhoseIssuerReadWasCancelledPassesTheCancelUp()
    {
        using var services = HostWhoseTokenManagerReadIsCancelled();
        var issuer = services.GetRequiredService<ITokenIssuer>();

        var result = await issuer.Issue(
            new IssuanceRequest
            {
                PrincipalId = Guid.NewGuid(),
                TenantId = Guid.NewGuid(),
                Audience = "api",
                Scopes = [],
                AuthenticationMethods = [],
            },
            TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ReadingTheSigningKeyWhoseResolutionWasCancelledPassesTheCancelUp()
    {
        using var services = HostWhoseTokenManagerReadIsCancelled();
        var credentials = services.GetRequiredService<ISigningCredentialProvider>();

        var result = await credentials.Current(TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}
