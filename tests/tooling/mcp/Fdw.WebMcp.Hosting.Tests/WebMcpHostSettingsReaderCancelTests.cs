using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.SecretManagers;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.WebMcp.Hosting.Tests;

/// <summary>
/// FDW-6830: a cancel at the WebMcp row read, the secret manager lookup or the client key read is passed up whole, never as "not configured" or as
/// a failed settings read. Every stand-in of a result-returning contract is strict.
/// </summary>
public class WebMcpHostSettingsReaderCancelTests
{
    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static void ShouldBeCancelled(Result result)
    {
        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    private static WebMcpHostSettingsReader Reader(IWebMcpImplementationConfiguration? row, Mock<ISecretManagerProvider> secretManagers)
    {
        var configurations = new Mock<IWebMcpConfigurationProvider>(MockBehavior.Strict);
        configurations.Setup(p => p.Get(WebMcpHosting.ConfigurationName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(row is null
                ? Cancelled<IWebMcpImplementationConfiguration>()
                : Result<IWebMcpImplementationConfiguration>.Succeeded(row));

        // Why Mock.Of for the settings: IEffectiveSettingsProvider returns no result, and none of these reads reaches it.
        return new WebMcpHostSettingsReader(
            configurations.Object, secretManagers.Object, new AuthenticationContextAccessor(), Mock.Of<IEffectiveSettingsProvider>(), NullLogger<WebMcpHostSettingsReader>.Instance);
    }

    [Fact]
    public async Task ReadingSettingsWhoseRowReadWasCancelledPassesTheCancelUp()
    {
        var result = await Reader(null, new Mock<ISecretManagerProvider>(MockBehavior.Strict)).Read(TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task ReadingSettingsWhoseSecretManagerLookupWasCancelledPassesTheCancelUp()
    {
        var secretManagers = new Mock<ISecretManagerProvider>(MockBehavior.Strict);
        secretManagers.Setup(p => p.Get("Main", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<ISecretManager>());

        var result = await Reader(new WebMcpRow { SecretManagerName = "Main", SecretKeyName = "webmcp-client-key" }, secretManagers)
            .Read(TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }

    [Fact]
    public async Task ReadingSettingsWhoseClientKeyReadWasCancelledPassesTheCancelUp()
    {
        var manager = new Mock<ISecretManager>(MockBehavior.Strict);
        manager.Setup(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled<SecretValue>());
        var secretManagers = new Mock<ISecretManagerProvider>(MockBehavior.Strict);
        secretManagers.Setup(p => p.Get("Main", It.IsAny<CancellationToken>())).ReturnsAsync(Result<ISecretManager>.Succeeded(manager.Object));

        var result = await Reader(new WebMcpRow { SecretManagerName = "Main", SecretKeyName = "webmcp-client-key" }, secretManagers)
            .Read(TestContext.Current.CancellationToken);

        ShouldBeCancelled(result.WithoutValue());
    }
}
