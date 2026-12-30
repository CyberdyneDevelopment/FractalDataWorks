using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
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
/// What a host's WebMcp row has to say before WebMCP is served, and that nothing it leaves out is
/// filled in.
/// </summary>
public class WebMcpHostSettingsReaderTests
{
    private readonly Mock<IWebMcpConfigurationProvider> _configurations = new();
    private readonly Mock<ISecretManagerProvider> _secretManagers = new();
    private readonly AuthenticationContextAccessor _accessor = new();
    private readonly Mock<IEffectiveSettingsProvider> _settings = new() { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };

    public WebMcpHostSettingsReaderTests()
    {
        _settings.Setup(s => s.Read<int>(SettingDefinitions.WebMcpToolSchemaMaxDepth, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(WebMcpCompositeCatalog.MaxDepth)));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ARowNamingNoClientKeyAndNoSelfAddressServesNeither()
    {
        var result = await Reader(new WebMcpRow()).Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.ApiKeyHeader.ShouldBe("X-Webmcp-Key");
        resultValue.ClientApiKey.ShouldBeNull();
        resultValue.SelfAddressSource.ShouldBeNull();
        resultValue.SelfBaseAddress.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task TheClientKeyIsReadFromTheSecretManagerTheRowNames()
    {
        var manager = new Mock<ISecretManager>();
        manager.Setup(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SecretValue>.Succeeded(new SecretValue("webmcp-client-key", "the-key")));
        _secretManagers.Setup(p => p.Get("Main", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ISecretManager>.Succeeded(manager.Object));

        var result = await Reader(new WebMcpRow { SecretManagerName = "Main", SecretKeyName = "webmcp-client-key" })
            .Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.ClientApiKey.ShouldBe("the-key");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task TheSecretManagerTheRowNamesIsResolvedInThePlatformsScope()
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.IsSystemContext).Returns(false);
        _accessor.Current = caller.Object;
        var sawSystem = false;
        var sawSystemOnRead = false;
        var manager = new Mock<ISecretManager>();
        manager.Setup(m => m.Execute(It.IsAny<ISecretManagerCommand<SecretValue>>(), It.IsAny<CancellationToken>()))
            .Callback(() => sawSystemOnRead = _accessor.Current?.IsSystemContext ?? false)
            .ReturnsAsync(Result<SecretValue>.Succeeded(new SecretValue("webmcp-client-key", "the-key")));
        _secretManagers.Setup(p => p.Get("Main", It.IsAny<CancellationToken>()))
            .Callback(() => sawSystem = _accessor.Current?.IsSystemContext ?? false)
            .ReturnsAsync(Result<ISecretManager>.Succeeded(manager.Object));

        var result = await Reader(new WebMcpRow { SecretManagerName = "Main", SecretKeyName = "webmcp-client-key" })
            .Read(TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        sawSystem.ShouldBeTrue("the lookup of the manager the row names runs in the platform's scope");
        sawSystemOnRead.ShouldBeTrue("the read of the key the row names runs in the platform's scope");
        _accessor.Current.ShouldBeSameAs(caller.Object);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ARowNamingTheSecretManagerWithoutTheKeyIsRefused()
    {
        var result = await Reader(new WebMcpRow { SecretManagerName = "Main" }).Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("SecretKeyName");
        _secretManagers.Verify(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ARowWithoutAHeaderIsRefused()
    {
        var result = await Reader(new WebMcpRow { ApiKeyHeader = "" }).Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("ApiKeyHeader");
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    [InlineData("127.0.0.1:5510")]
    [InlineData("/relative")]
    [InlineData("ftp://127.0.0.1/")]
    public async Task ASelfAddressThatIsNotAnAbsoluteHttpAddressIsRefused(string address)
    {
        var result = await Reader(new WebMcpRow { SelfAddressSource = "FixedAddress", SelfBaseAddress = address })
            .Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("is not an absolute http or https address");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ARowThatIsNotThereIsNotConfigured()
    {
        _configurations.Setup(p => p.Get(WebMcpHosting.ConfigurationName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "no row", "TEST-31001")));
        var reader = new WebMcpHostSettingsReader(_configurations.Object, _secretManagers.Object, _accessor, _settings.Object, NullLogger<WebMcpHostSettingsReader>.Instance);

        var result = await reader.Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("not configured");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ARowThatCannotBeReadKeepsTheReadsFailure()
    {
        _configurations.Setup(p => p.Get(WebMcpHosting.ConfigurationName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("the store is down")));
        var reader = new WebMcpHostSettingsReader(_configurations.Object, _secretManagers.Object, _accessor, _settings.Object, NullLogger<WebMcpHostSettingsReader>.Instance);

        var result = await reader.Read(TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldBe("the store is down");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task TheRowIsReadOnce()
    {
        var reader = Reader(new WebMcpRow { SelfAddressSource = "FixedAddress", SelfBaseAddress = "http://127.0.0.1:5510" });

        (await reader.Read(TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        var second = await reader.Read(TestContext.Current.CancellationToken);

        second.ShouldHaveSucceeded()!.SelfBaseAddress.ShouldBe(new Uri("http://127.0.0.1:5510"));
        _configurations.Verify(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task TheListeningAddressSourceReadsNoAddressFromTheRow()
    {
        var result = await Reader(new WebMcpRow { SelfAddressSource = "ListeningAddress" }).Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.SelfAddressSource.ShouldBeOfType<ListeningAddressSource>();
        resultValue.SelfBaseAddress.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task TheFixedAddressSourceReadsTheRowsAddress()
    {
        var result = await Reader(new WebMcpRow { SelfAddressSource = "FixedAddress", SelfBaseAddress = "http://10.0.0.5:8080" })
            .Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.SelfAddressSource.ShouldBeOfType<FixedAddressSource>();
        resultValue.SelfBaseAddress.ShouldBe(new Uri("http://10.0.0.5:8080"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AnAddressStatedWithNoSourceIsRefusedRatherThanReadAsFixed()
    {
        // Today's rows say only SelfBaseAddress; the row has to say where the address comes from.
        var result = await Reader(new WebMcpRow { SelfBaseAddress = "http://127.0.0.1:5510" }).Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("and no SelfAddressSource");
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    [InlineData("HostHeader")]
    [InlineData("RequestHost")]
    [InlineData("Host")]
    [InlineData("Listening")]
    public async Task ASourceNoOptionAnswersToIsRefused(string source)
    {
        // There is no source that reads the request's Host header: the caller controls it.
        var result = await Reader(new WebMcpRow { SelfAddressSource = source }).Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("no source answers to it");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task TheFixedAddressSourceWithNoAddressIsRefused()
    {
        var result = await Reader(new WebMcpRow { SelfAddressSource = "FixedAddress" }).Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("the fixed address it chose is missing");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task TheListeningAddressSourceWithAnAddressStatedIsRefused()
    {
        // An address the chosen source would never read is a row that contradicts itself.
        var result = await Reader(new WebMcpRow { SelfAddressSource = "ListeningAddress", SelfBaseAddress = "http://127.0.0.1:5510" })
            .Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("which does not read SelfBaseAddress");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task TheSchemaDepthIsTheStatedSetting()
    {
        var result = await Reader(new WebMcpRow()).Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue.ShouldNotBeNull().SchemaMaxDepth.ShouldBe(WebMcpCompositeCatalog.MaxDepth);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ADepthThatIsNotSetIsRefusedNamingTheSettingNotReadAsNoLimit()
    {
        _settings.Setup(s => s.Read<int>(SettingDefinitions.WebMcpToolSchemaMaxDepth, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Nothing));

        var result = await Reader(new WebMcpRow()).Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages[^1].Code.ShouldNotBeNull().ShouldEndWith("-61017");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("WebMcpToolSchemaMaxDepth");
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task ADepthThatIsNotPositiveIsRefused(int stated)
    {
        _settings.Setup(s => s.Read<int>(SettingDefinitions.WebMcpToolSchemaMaxDepth, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(stated)));

        var result = await Reader(new WebMcpRow()).Read(TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Messages[^1].Code.ShouldNotBeNull().ShouldEndWith("-61017");
    }

    private WebMcpHostSettingsReader Reader(WebMcpRow row)
    {
        _configurations.Setup(p => p.Get(WebMcpHosting.ConfigurationName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IWebMcpImplementationConfiguration>.Succeeded(row));
        return new WebMcpHostSettingsReader(_configurations.Object, _secretManagers.Object, _accessor, _settings.Object, NullLogger<WebMcpHostSettingsReader>.Instance);
    }
}
