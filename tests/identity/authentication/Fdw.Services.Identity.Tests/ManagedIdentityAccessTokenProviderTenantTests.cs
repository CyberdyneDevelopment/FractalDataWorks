using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Identity;
using Fdw.Services.Identity.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Identity.Tests;

/// <summary>
/// FDW-9304: the token cache is shared by every tenant, and two tenants may each hold an identity of one name
/// (FDW-9266). A token issued for one tenant's identity is returned only to that identity.
/// </summary>
public sealed class ManagedIdentityAccessTokenProviderTenantTests
{
    private const string Shared = "partner-api";
    private const string Audience = "https://partner.example.dev";
    private static readonly Guid IdentityOfA = Guid.Parse("a0000000-0000-4000-8000-00000000000a");
    private static readonly Guid IdentityOfB = Guid.Parse("b0000000-0000-4000-8000-00000000000b");

    private sealed class Held
    {
        public int Acquisitions;
    }

    private static (ManagedIdentityAccessTokenProvider Provider, Held Held) ProviderFor(IdentityTokenCache cache, Guid identityId, string issues)
    {
        var held = new Held();
        var service = new Mock<IIdentityService>();
        service.Setup(s => s.IdentityId).Returns(identityId);
        service.Setup(s => s.Acquire(It.IsAny<IdentityTokenRequest>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                Interlocked.Increment(ref held.Acquisitions);
                return Task.FromResult(Result<IssuedIdentityToken>.Succeeded(
                    new IssuedIdentityToken(issues, "Bearer", "https://login.example.dev", Audience, DateTimeOffset.UtcNow.AddMinutes(10))));
            });
        var identities = new Mock<IIdentityServiceProvider>();
        identities.Setup(i => i.Get(Shared, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IIdentityService>.Succeeded(service.Object));
        return (new ManagedIdentityAccessTokenProvider(identities.Object, cache, Shared, new IdentityTokenRequest(Audience)), held);
    }

    private static string? TokenOf(Result<string> obtained)
    {
        obtained.HasSucceeded(out var token).ShouldBeTrue(obtained.CurrentMessage);
        return token;
    }

    private static IdentityTokenCache Cache() => new(NullLogger<IdentityTokenCache>.Instance, TimeSpan.FromSeconds(60));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TwoTenantsHoldingOneNameAtOneAudienceEachGetTheirOwnToken()
    {
        var cache = Cache();
        var (a, heldA) = ProviderFor(cache, IdentityOfA, "token-of-a");
        var (b, heldB) = ProviderFor(cache, IdentityOfB, "token-of-b");

        var firstOfA = await a.GetAccessToken(TestContext.Current.CancellationToken);
        var firstOfB = await b.GetAccessToken(TestContext.Current.CancellationToken);
        var secondOfA = await a.GetAccessToken(TestContext.Current.CancellationToken);
        var secondOfB = await b.GetAccessToken(TestContext.Current.CancellationToken);

        TokenOf(firstOfA).ShouldBe("token-of-a");
        TokenOf(firstOfB).ShouldBe("token-of-b");
        TokenOf(secondOfA).ShouldBe("token-of-a");
        TokenOf(secondOfB).ShouldBe("token-of-b");
        heldA.Acquisitions.ShouldBe(1);
        heldB.Acquisitions.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task DroppingOneTenantsTokenLeavesTheOthers()
    {
        var cache = Cache();
        var (a, heldA) = ProviderFor(cache, IdentityOfA, "token-of-a");
        var (b, heldB) = ProviderFor(cache, IdentityOfB, "token-of-b");
        await a.GetAccessToken(TestContext.Current.CancellationToken);
        await b.GetAccessToken(TestContext.Current.CancellationToken);

        a.InvalidateCachedToken();
        await a.GetAccessToken(TestContext.Current.CancellationToken);
        await b.GetAccessToken(TestContext.Current.CancellationToken);

        heldA.Acquisitions.ShouldBe(2);
        heldB.Acquisitions.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Security")]
    public async Task AnIdentityWithoutAnIdIsAFailure()
    {
        var (provider, held) = ProviderFor(Cache(), Guid.Empty, "token-of-nobody");

        var token = await provider.GetAccessToken(TestContext.Current.CancellationToken);

        token.IsFailure.ShouldBeTrue();
        held.Acquisitions.ShouldBe(0);
    }

    // FDW-10743: the reason there is no token reaches the caller.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnIdentityThatIsNotThereOrCannotBeReadIsAFailure()
    {
        var missing = await Answering(Result<IIdentityService>.NoValue()).GetAccessToken(TestContext.Current.CancellationToken);
        var unreadable = await Answering(Failure.From(new GenericMessage(MessageSeverity.Error, "the store is down", "TEST-71001")))
            .GetAccessToken(TestContext.Current.CancellationToken);

        missing.IsFailure.ShouldBeTrue();
        missing.CurrentMessage.ShouldNotBeNull().ShouldContain(Shared);
        unreadable.IsFailure.ShouldBeTrue();
        unreadable.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("TEST-71001");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATokenThatIsRefusedIsTheProvidersFailure()
    {
        var service = new Mock<IIdentityService>();
        service.Setup(s => s.IdentityId).Returns(IdentityOfA);
        service.Setup(s => s.Acquire(It.IsAny<IdentityTokenRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "the credential was rejected", "TEST-41001")));

        var token = await Answering(Result<IIdentityService>.Succeeded(service.Object)).GetAccessToken(TestContext.Current.CancellationToken);

        token.IsFailure.ShouldBeTrue();
        token.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("TEST-41001");
    }

    private static ManagedIdentityAccessTokenProvider Answering(Result<IIdentityService> identity)
    {
        var identities = new Mock<IIdentityServiceProvider>();
        identities.Setup(i => i.Get(Shared, It.IsAny<CancellationToken>())).ReturnsAsync(identity);
        return new ManagedIdentityAccessTokenProvider(identities.Object, Cache(), Shared, new IdentityTokenRequest(Audience));
    }
}
