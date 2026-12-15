using System.Threading;
using System.Threading.Tasks;
using Fdw.Aegis.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.SecretManagers;
using Fdw.Services.SecretManagers.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Aegis.McpServer.Tests;

/// <summary>
/// FDW-9246: the secret manager an approval request names is a name the request's tenant stated, so it is looked up in the caller's own session and never in the platform's scope.
/// </summary>
[Trait("Category", "Security")]
public sealed class AegisInjectorTenantScopeTests
{
    [Fact]
    public async Task AManagerThatOnlyThePlatformReachesIsRefusedAndTheLookupIsNeverElevated()
    {
        var accessor = new AuthenticationContextAccessor();
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.IsSystemContext).Returns(false);
        accessor.Current = caller.Object;
        var sawSystem = false;

        // The row policy answers a manager of the system tenant to the system context only.
        var provider = new Mock<ISecretManagerProvider>();
        provider.Setup(p => p.Get("SystemOnly", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                sawSystem = accessor.Current?.IsSystemContext ?? false;
                return sawSystem
                    ? GenericResult<ISecretManager>.Success(new Mock<ISecretManager>().Object)
                    : GenericResult<ISecretManager>.Failure(new GenericMessage("no such manager"));
            });
        var target = new Mock<IAegisInjectionTarget>(MockBehavior.Strict);
        var injector = new AegisInjector(provider.Object, target.Object, NullLogger<AegisInjector>.Instance);

        var result = await injector.Execute(
            new ApprovalRequest { SecretManagerName = "SystemOnly", SecretKeyName = "any-key" },
            TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        sawSystem.ShouldBeFalse("the lookup runs in the caller's session, as the tenant that stated the name");
        accessor.Current.ShouldBeSameAs(caller.Object);
        target.VerifyNoOtherCalls();
    }
}
