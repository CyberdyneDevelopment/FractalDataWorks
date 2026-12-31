using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Aegis.Abstractions;
using Fdw.Results;
using Fdw.Services.SecretManagers;
using Fdw.Services.SecretManagers.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Aegis.McpServer.Tests;

/// <summary>
/// FDW-6830: a cancel at either read of the injection (the secret manager lookup, the secret itself) is passed up whole, never as the
/// "secret resolution failed" failure. Every stand-in is strict.
/// </summary>
public sealed class AegisInjectorCancelTests
{
    private static ApprovalRequest Request() => new()
    {
        CorrelationId = Guid.NewGuid(),
        ConnectionName = "Downstream",
        CommandName = "ReadThing",
        SecretManagerName = "Vault",
        SecretKeyName = "Token",
    };

    private static AegisInjector Injector(Mock<ISecretManagerProvider> managers) =>
        new(managers.Object, new Mock<IAegisInjectionTarget>(MockBehavior.Strict).Object, NullLogger<AegisInjector>.Instance);

    private static void ShouldBeCancelled(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task AnInjectionWhoseSecretManagerLookupWasCancelledPassesTheCancelUp()
    {
        var managers = new Mock<ISecretManagerProvider>(MockBehavior.Strict);
        managers.Setup(m => m.Get("Vault", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<ISecretManager>());

        var result = await Injector(managers).Execute(Request(), TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task AnInjectionWhoseSecretReadWasCancelledPassesTheCancelUp()
    {
        var manager = new Mock<ISecretManager>(MockBehavior.Strict);
        manager.Setup(m => m.Execute<SecretValue>(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<SecretValue>());
        var managers = new Mock<ISecretManagerProvider>(MockBehavior.Strict);
        managers.Setup(m => m.Get("Vault", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ISecretManager>.Succeeded(manager.Object));

        var result = await Injector(managers).Execute(Request(), TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }
}
