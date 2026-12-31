using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.WebMcp.Hosting.Tests;

/// <summary>
/// The WebMCP three-phase registrant: it maps the script only when Initialize runs, refuses a host that registers
/// no source for its settings, and stops one whose settings cannot be read from starting.
/// </summary>
public class WebMcpHostingTests
{
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void ADeferredInitializeClaimsThePhaseWithoutMappingTheScript()
    {
        using var app = Composed(Stored(new WebMcpRow()));

        WebMcpHosting.Initialize(app, defer: true).IsSuccess.ShouldBeTrue();

        Routes(app).ShouldNotContain(WebMcpHosting.ScriptPath);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void InitializeMapsTheScript()
    {
        using var app = Composed(Stored(new WebMcpRow()));

        var result = WebMcpHosting.Initialize(app);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        Routes(app).ShouldContain(WebMcpHosting.ScriptPath);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void AHostWithoutTheWebMcpConfigurationDomainIsRefused()
    {
        using var app = Composed(configurations: null);

        var result = WebMcpHosting.Initialize(app);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(nameof(IWebMcpConfigurationProvider));
        Routes(app).ShouldNotContain(WebMcpHosting.ScriptPath);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public void AHostWithoutTheSettingsProviderIsRefusedNamingIt()
    {
        // The depth a tool may nest is a setting; with no provider to state it, nothing is assumed.
        using var app = Composed(Stored(new WebMcpRow()), withSettings: false);

        var result = WebMcpHosting.Initialize(app);

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(nameof(IEffectiveSettingsProvider));
        Routes(app).ShouldNotContain(WebMcpHosting.ScriptPath);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task TheScriptIsRevalidatedOnEveryRequestByItsOwnTag()
    {
        using var app = Composed(Stored(new WebMcpRow()));
        WebMcpHosting.Initialize(app).IsSuccess.ShouldBeTrue();

        var first = await Requested(app, ifNoneMatch: null);

        first.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        first.Response.Headers.CacheControl.ToString().ShouldBe("no-cache");
        var tag = first.Response.Headers.ETag.ToString();
        tag.ShouldStartWith("\"");
        first.Response.Body.Length.ShouldBeGreaterThan(0);

        // A cache that compressed the script weakens the tag; the copy it holds is still this one.
        var again = await Requested(app, ifNoneMatch: "W/" + tag);

        again.Response.StatusCode.ShouldBe(StatusCodes.Status304NotModified);
        again.Response.Headers.ETag.ToString().ShouldBe(tag);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task ACopyOfAnotherCatalogueIsAnsweredInFull()
    {
        using var app = Composed(Stored(new WebMcpRow()));
        WebMcpHosting.Initialize(app).IsSuccess.ShouldBeTrue();

        var answered = await Requested(app, ifNoneMatch: "\"an-older-catalogue\"");

        answered.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        answered.Response.Body.Length.ShouldBeGreaterThan(0);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AHostWhoseRowGivesNoKeyHeaderDoesNotStartAndTheRefusalSaysWhy()
    {
        await using var app = Composed(Stored(new WebMcpRow { ApiKeyHeader = string.Empty }));
        WebMcpHosting.Initialize(app).IsSuccess.ShouldBeTrue();

        var refused = await Should.ThrowAsync<WebMcpStartRefusedException>(() => app.StartAsync(TestContext.Current.CancellationToken));

        refused.Message.ShouldContain(nameof(WebMcpRow.ApiKeyHeader));
        refused.Messages.ShouldHaveSingleItem().Message.ShouldContain(nameof(WebMcpRow.ApiKeyHeader));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AHostWhoseInitializeDidNotRunStartsWhateverItsRowHolds()
    {
        // A host that defers the phase and never runs it serves no WebMCP, so nothing is asked of its row.
        await using var app = Composed(Stored(new WebMcpRow { ApiKeyHeader = string.Empty }));
        WebMcpHosting.Initialize(app, defer: true).IsSuccess.ShouldBeTrue();

        await app.StartAsync(TestContext.Current.CancellationToken);

        app.Urls.ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AStartedHostServesTheScriptOnItsFirstRequest()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = Composed(Stored(new WebMcpRow()));
        WebMcpHosting.Initialize(app).IsSuccess.ShouldBeTrue();
        await app.StartAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        using var answered = await client.GetAsync(new Uri(WebMcpHosting.ScriptPath, UriKind.Relative), cancellationToken);

        answered.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await answered.Content.ReadAsStringAsync(cancellationToken)).ShouldNotBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task TheStartHandsItsTokenToTheReadOfTheRow()
    {
        using var stopped = new CancellationTokenSource();
        var configurations = new Mock<IWebMcpConfigurationProvider>();
        configurations.Setup(p => p.Get(WebMcpHosting.ConfigurationName, stopped.Token)).ReturnsAsync(Result<IWebMcpImplementationConfiguration>.Succeeded(new WebMcpRow()));
        await using var app = Composed(configurations.Object);
        WebMcpHosting.Initialize(app).IsSuccess.ShouldBeTrue();

        await app.Services.GetServices<IHostedService>().OfType<WebMcpHostStart>().Single().StartAsync(stopped.Token);

        configurations.Verify(p => p.Get(WebMcpHosting.ConfigurationName, stopped.Token), Times.Once);
    }

    /// <summary>One GET of the script, through the endpoint the app mapped for it.</summary>
    private static async Task<HttpContext> Requested(WebApplication app, string? ifNoneMatch)
    {
        var endpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(static source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(static e => string.Equals("/" + e.RoutePattern.RawText!.TrimStart('/'), WebMcpHosting.ScriptPath, StringComparison.Ordinal));
        var context = new DefaultHttpContext { RequestServices = app.Services };
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = WebMcpHosting.ScriptPath;
        if (ifNoneMatch is not null)
        {
            context.Request.Headers.IfNoneMatch = ifNoneMatch;
        }

        context.Response.Body = new MemoryStream();
        await endpoint.RequestDelegate!(context);
        return context;
    }

    /// <summary>The route patterns the app has mapped.</summary>
    private static string[] Routes(WebApplication app)
        => ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(static source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Select(static endpoint => "/" + endpoint.RoutePattern.RawText!.TrimStart('/'))
            .ToArray();

    /// <summary>The WebMcp domain's provider, holding one row under the name the host reads.</summary>
    private static IWebMcpConfigurationProvider Stored(WebMcpRow row)
    {
        var configurations = new Mock<IWebMcpConfigurationProvider>();
        configurations.Setup(p => p.Get(WebMcpHosting.ConfigurationName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IWebMcpImplementationConfiguration>.Succeeded(row));
        return configurations.Object;
    }

    /// <summary>A web host with the registrant registered, the WebMcp domain when given its provider, and a settings provider stating the depth when asked for one.</summary>
    private static WebApplication Composed(IWebMcpConfigurationProvider? configurations, bool withSettings = true)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        if (configurations is not null)
        {
            builder.Services.AddSingleton(configurations);
        }

        builder.Services.AddSingleton(new Mock<ISecretManagerProvider>().Object);
        if (withSettings)
        {
            var depth = WebMcpCompositeCatalog.MaxDepth;
            var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
            settings.Setup(s => s.Read<int>(SettingDefinitions.WebMcpToolSchemaMaxDepth, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(depth)));
            builder.Services.AddSingleton(settings.Object);
        }

        WebMcpHosting.Register(builder).IsSuccess.ShouldBeTrue();
        return builder.Build();
    }
}
