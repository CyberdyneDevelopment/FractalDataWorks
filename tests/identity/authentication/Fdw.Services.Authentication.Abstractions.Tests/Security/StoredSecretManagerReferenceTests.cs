using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.SecretManagers;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Commands;

namespace Fdw.Services.Authentication.Abstractions.Tests.Security;

/// <summary>
/// Tests for <see cref="StoredSecretManagerReference"/>: a stored secret manager reference is resolved in the platform's scope and in no other (FDW-9246).
/// </summary>
public class StoredSecretManagerReferenceTests
{
    private static (Mock<ISecretManagerProvider> Provider, AuthenticationContextAccessor Accessor, Mock<IAuthenticationContext> Caller, bool[] SawSystem) Arrange()
    {
        var accessor = new AuthenticationContextAccessor();
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.IsSystemContext).Returns(false);
        accessor.Current = caller.Object;

        var sawSystem = new bool[1];
        var provider = new Mock<ISecretManagerProvider>();
        provider
            .Setup(p => p.Get("Platform", It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await Task.Yield();
                sawSystem[0] = accessor.Current?.IsSystemContext ?? false;
                return GenericResult<ISecretManager>.Success(new Mock<ISecretManager>().Object);
            });
        return (provider, accessor, caller, sawSystem);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheLookupRunsInThePlatformsScope()
    {
        var (provider, accessor, _, sawSystem) = Arrange();

        var resolved = await provider.Object.Resolve(accessor, "Platform", TestContext.Current.CancellationToken);

        resolved.IsSuccess.ShouldBeTrue();
        sawSystem[0].ShouldBeTrue("the provider is asked while the system context is the current one");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheCallersSessionIsBackWhenTheLookupReturns()
    {
        var (provider, accessor, caller, _) = Arrange();

        await provider.Object.Resolve(accessor, "Platform", TestContext.Current.CancellationToken);

        accessor.Current.ShouldBeSameAs(caller.Object);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ARefusalOfTheProviderIsReturnedAndTheCallersSessionIsBack()
    {
        var (provider, accessor, caller, _) = Arrange();
        provider
            .Setup(p => p.Get("Missing", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ISecretManager>.Failure(new GenericMessage("the manager is not here")));

        var resolved = await provider.Object.Resolve(accessor, "Missing", TestContext.Current.CancellationToken);

        resolved.IsFailure.ShouldBeTrue();
        resolved.CurrentMessage.ShouldBe("the manager is not here");
        accessor.Current.ShouldBeSameAs(caller.Object);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AProviderThatThrowsStillGivesTheCallersSessionBack()
    {
        var (provider, accessor, caller, _) = Arrange();
        provider
            .Setup(p => p.Get("Throws", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("the lookup threw"));

        await Should.ThrowAsync<InvalidOperationException>(() => provider.Object.Resolve(accessor, "Throws", TestContext.Current.CancellationToken));

        accessor.Current.ShouldBeSameAs(caller.Object);
    }
    private static (Mock<ISecretManager> Manager, AuthenticationContextAccessor Accessor, Mock<IAuthenticationContext> Caller, bool[] SawSystem) ArrangeRead()
    {
        var accessor = new AuthenticationContextAccessor();
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.IsSystemContext).Returns(false);
        accessor.Current = caller.Object;

        var sawSystem = new bool[1];
        var manager = new Mock<ISecretManager>();
        manager
            .Setup(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                await Task.Yield();
                sawSystem[0] = accessor.Current?.IsSystemContext ?? false;
                return GenericResult<SecretValue>.Success(new SecretValue("Key", "value"));
            });
        return (manager, accessor, caller, sawSystem);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheReadOfAPlatformStatedSecretRunsInThePlatformsScope()
    {
        var (manager, accessor, _, sawSystem) = ArrangeRead();

        var read = await manager.Object.ExecuteInPlatformScope(accessor, GetSecretManagerCommand.Latest(container: null, secretKey: "Key"), TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue();
        sawSystem[0].ShouldBeTrue("the manager is asked while the system context is the current one");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheCallersSessionIsBackWhenTheReadReturns()
    {
        var (manager, accessor, caller, _) = ArrangeRead();

        await manager.Object.ExecuteInPlatformScope(accessor, GetSecretManagerCommand.Latest(container: null, secretKey: "Key"), TestContext.Current.CancellationToken);

        accessor.Current.ShouldBeSameAs(caller.Object);
        accessor.Current!.IsSystemContext.ShouldBeFalse("no system context is left open after the read");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AManagerThatThrowsOnTheReadStillGivesTheCallersSessionBack()
    {
        var (manager, accessor, caller, _) = ArrangeRead();
        manager
            .Setup(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("the read threw"));

        await Should.ThrowAsync<InvalidOperationException>(() => manager.Object.ExecuteInPlatformScope(
            accessor, GetSecretManagerCommand.Latest(container: null, secretKey: "Key"), TestContext.Current.CancellationToken));

        accessor.Current.ShouldBeSameAs(caller.Object);
    }
}
