using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.Settings;
using Fdw.WebMcp.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.WebMcp.Mcp.Tests;

/// <summary>
/// The MCP bridge's three-phase registrant: what it registers, and what stops it from being served.
/// </summary>
public class WebMcpMcpCompositionTests
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void RegisterComposesTheMcpServerAndItsInvoker()
    {
        var builder = Host.CreateApplicationBuilder();

        WebMcpHosting.Register(builder).IsSuccess.ShouldBeTrue();
        var result = WebMcpMcpHosting.Register(builder);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        builder.Services.ShouldContain(descriptor => descriptor.ServiceType == typeof(WebMcpToolInvoker));
        builder.Services.ShouldContain(descriptor => descriptor.ServiceType == typeof(WebMcpMcpCatalog));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void ADeferredInitializeClaimsThePhaseWithoutMappingAnything()
    {
        using var app = Composed(new McpRow { SelfAddressSource = "FixedAddress", SelfBaseAddress = "http://127.0.0.1:5510" });

        WebMcpMcpHosting.Initialize(app, defer: true).IsSuccess.ShouldBeTrue();

        RouteCount(app).ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void AHostWithoutARouteTableIsRefused()
    {
        using var host = Host.CreateApplicationBuilder().Build();

        var result = WebMcpMcpHosting.Initialize(host);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("route table");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AHostWhoseRowGivesNoSelfAddressSourceDoesNotStart()
    {
        // A bridge that cannot reach its own routes would accept a tool call and have nowhere to
        // send it. It is never inferred from the request's Host header, which the caller sets.
        await using var app = Composed(new McpRow());
        WebMcpMcpHosting.Initialize(app).IsSuccess.ShouldBeTrue();

        var refused = await Should.ThrowAsync<WebMcpStartRefusedException>(() => app.StartAsync(TestContext.Current.CancellationToken));

        refused.Message.ShouldContain("Required configuration 'SelfAddressSource' is missing");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AHostThatServesNoBridgeStartsWithARowThatGivesNoSource()
    {
        await using var app = Composed(new McpRow());
        WebMcpMcpHosting.Initialize(app, defer: true).IsSuccess.ShouldBeTrue();

        await app.StartAsync(TestContext.Current.CancellationToken);

        app.Urls.ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void ARowNamingTheListeningAddressMapsTheEndpointWithoutReadingAnAddressBeforeStart()
    {
        // Kestrel has not bound before the host starts, so the address is not read here.
        using var app = Composed(new McpRow { SelfAddressSource = "ListeningAddress" });

        var result = WebMcpMcpHosting.Initialize(app);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        RouteCount(app).ShouldBeGreaterThan(0);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void ARowNamingAFixedSelfAddressMapsTheEndpoint()
    {
        using var app = Composed(new McpRow { SelfAddressSource = "FixedAddress", SelfBaseAddress = "http://127.0.0.1:5510" });

        var result = WebMcpMcpHosting.Initialize(app);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        RouteCount(app).ShouldBeGreaterThan(0);
    }

    /// <summary>How many endpoints the app has mapped.</summary>
    private static int RouteCount(WebApplication app)
        => ((IEndpointRouteBuilder)app).DataSources.SelectMany(static source => source.Endpoints).Count();

    /// <summary>A web host with both registrants and a WebMcp row, before Initialize.</summary>
    private static WebApplication Composed(McpRow row)
    {
        var configurations = new Mock<IWebMcpConfigurationProvider>();
        configurations.Setup(p => p.Get(WebMcpHosting.ConfigurationName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IWebMcpImplementationConfiguration>.Succeeded(row));

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(configurations.Object);
        builder.Services.AddSingleton(new Mock<ISecretManagerProvider>().Object);
        var depth = BridgeCatalog.MaxDepth;
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<int>(SettingDefinitions.WebMcpToolSchemaMaxDepth, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(depth)));
        builder.Services.AddSingleton(settings.Object);
        WebMcpHosting.Register(builder).IsSuccess.ShouldBeTrue();
        WebMcpMcpHosting.Register(builder).IsSuccess.ShouldBeTrue();
        return builder.Build();
    }
}
