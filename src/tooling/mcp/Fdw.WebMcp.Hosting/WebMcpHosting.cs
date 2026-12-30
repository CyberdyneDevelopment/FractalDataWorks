using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.WebMcp.Hosting;

/// <summary>
/// Registers a host's WebMCP surface and serves it: the tool registry, the script generator and the
/// settings reader, then <c>GET /.well-known/webmcp.js</c>.
/// </summary>
/// <remarks>
/// <para>
/// A three-phase registrant: a reference to this package is the registration intent, and the host
/// names nothing but where Initialize runs. What the script carries -- the client key's header, the
/// key itself -- is read from the host's WebMcp configuration row, never from code.
/// </para>
/// <para>
/// Initialize maps the script and reads nothing. The settings are read, and the declared tools are resolved against
/// the route table, when the host starts and before it listens (FDW-9110), so where Initialize runs among the host's
/// other phases does not matter: every route mapped before the host starts is in the table.
/// </para>
/// </remarks>
[PlatformServiceProvider(ServiceCategory = "WebMcp")]
public sealed class WebMcpHosting
{
    /// <summary>The path the script is served on.</summary>
    public const string ScriptPath = "/.well-known/webmcp.js";

    /// <summary>Gets or sets the name of the WebMcp configuration row this host reads.</summary>
    /// <remarks>A fixed value a deployment can change rather than one nothing can override.</remarks>
    public static string ConfigurationName { get; set; } = "WebMcp";

    /// <summary>Phase 1a: nothing to configure; the settings are read when the host starts.</summary>
    /// <param name="builder">The host application builder.</param>
    /// <param name="loggerFactory">Optional logger factory for startup diagnostics.</param>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    /// <returns>The builder, for chaining.</returns>
    [ReturnsResultCodes]
    public static Result<IHostApplicationBuilder> Configure(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
        => Result<IHostApplicationBuilder>.Succeeded(builder);

    /// <summary>Phase 1b: registers the tool registry, the script generator, the settings reader and the start that reads the settings.</summary>
    /// <param name="builder">The host application builder.</param>
    /// <param name="loggerFactory">Optional logger factory for startup diagnostics.</param>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    /// <returns>The builder, for chaining.</returns>
    [ReturnsResultCodes]
    public static Result<IHostApplicationBuilder> Register(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
    {
        // Why: defer is the host claiming this phase to run at a position it chooses.
        // Stateless, so there is no flag to set - returning is the whole of it.
        if (defer)
        {
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        }

        var registry = new WebMcpToolRegistry();
        builder.Services.TryAddSingleton<IWebMcpToolRegistry>(registry);
        builder.Services.TryAddSingleton(registry);
        builder.Services.TryAddSingleton<WebMcpJsGenerator>();
        // The reader looks up the secret manager its row names in the platform's scope, which is set on this accessor (FDW-9246).
        builder.Services.TryAddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();
        builder.Services.TryAddSingleton<WebMcpHostSettingsReader>();
        builder.Services.TryAddSingleton<WebMcpRouteTable>();
        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, WebMcpHostStart>());
        WebMcpLog<WebMcpHosting>.Registered(loggerFactory?.CreateLogger<WebMcpHosting>() ?? NullLogger<WebMcpHosting>.Instance);
        return Result<IHostApplicationBuilder>.Succeeded(builder);
    }

    /// <summary>
    /// Phase 2: checks that the host has what WebMCP is served from and maps the script. The settings are
    /// read when the host starts; see the remarks on this type.
    /// </summary>
    /// <param name="host">The built host.</param>
    /// <param name="loggerFactory">Optional logger factory.</param>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    /// <returns>The host, or a failure naming what stops WebMCP from being served.</returns>
    [ReturnsResultCodes(60002, 61018, 91010)]
    public static Result<IHost> Initialize(IHost host, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
    {
        // Why: defer is the host claiming this phase to run at a position it chooses.
        // Stateless, so there is no flag to set - returning is the whole of it.
        if (defer)
        {
            return Result<IHost>.Succeeded(host);
        }

        ILogger<WebMcpHosting> logger = loggerFactory?.CreateLogger<WebMcpHosting>() ?? NullLogger<WebMcpHosting>.Instance;
        if (host is not IEndpointRouteBuilder endpoints)
        {
            return Failure.From(WebMcpLog<WebMcpHosting>.NoRouteTable(logger, host.GetType().Name));
        }

        var required = RequireServices(host.Services, logger);
        if (!required.IsSuccess)
        {
            return required.PassUp<IHost>();
        }

        host.Services.GetRequiredService<WebMcpRouteTable>().Endpoints = endpoints;
        var generator = host.Services.GetRequiredService<WebMcpJsGenerator>();
        var reader = host.Services.GetRequiredService<WebMcpHostSettingsReader>();
        endpoints.MapGet(ScriptPath, (HttpContext httpContext, CancellationToken cancellationToken) => Script(httpContext, generator, reader, logger, cancellationToken))
            .ExcludeFromDescription();

        WebMcpLog<WebMcpHosting>.ScriptMapped(logger, ScriptPath);
        return Result<IHost>.Succeeded(host);
    }

    /// <summary>The catalogue as one request gets it: in full, or 304 when the copy the caller holds is this one.</summary>
    /// <param name="httpContext">The request.</param>
    /// <param name="generator">Writes the catalogue as it is now.</param>
    /// <param name="reader">The host's WebMCP settings; the start has read them, so this asks no store.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The request's token.</param>
    /// <returns>The script, or 304 Not Modified; 500 when the settings cannot be read, which stops a host from starting.</returns>
    /// <remarks>
    /// Why no-cache with an ETag rather than a max-age: the catalogue is the endpoint registry's, so it changes with every
    /// deploy, and a cache that keeps it (a CDN in front of the host held one for hours) hides a deploy's tools from every
    /// agent. no-cache lets a cache keep it but never answer from it without asking; asking costs a 304. The tag is the
    /// script's own hash, so it changes exactly when the catalogue does. A CDN that compresses the script may weaken the tag
    /// (W/"..."), which still holds it.
    /// </remarks>
    private static async Task<IResult> Script(HttpContext httpContext, WebMcpJsGenerator generator, WebMcpHostSettingsReader reader, ILogger<WebMcpHosting> logger, CancellationToken cancellationToken)
    {
        var settings = await reader.Read(cancellationToken).ConfigureAwait(false);
        if (!settings.HasSucceeded(out var settingsValue) || settingsValue is not { } resolved)
        {
            // A browser asks for a script, so it is told 500 and nothing of the host's settings.
            settings.LogAndEnd(reason => WebMcpLog<WebMcpHosting>.ScriptNotServed(logger, ScriptPath, reason.Message));
            return Microsoft.AspNetCore.Http.Results.StatusCode(StatusCodes.Status500InternalServerError);
        }

        var script = generator.Generate(resolved);
        var tag = string.Concat("\"", System.Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(script))), "\"");
        httpContext.Response.Headers.CacheControl = "no-cache";
        httpContext.Response.Headers.ETag = tag;

        return httpContext.Request.Headers.IfNoneMatch.ToString().Contains(tag, System.StringComparison.Ordinal)
            ? Microsoft.AspNetCore.Http.Results.StatusCode(StatusCodes.Status304NotModified)
            : Microsoft.AspNetCore.Http.Results.Content(script, "application/javascript");
    }

    /// <summary>Checks that the host registers the services its WebMCP settings are read from.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="services">The built host's services.</param>
    /// <param name="logger">Receives a message when a service is missing.</param>
    /// <returns>Success, or a failure that gives the missing service.</returns>
    /// <remarks>
    /// Shared with the MCP bridge's registrant, which serves the same settings over a second transport.
    /// </remarks>
    [ReturnsResultCodes(60002)]
    public static Result RequireServices<TOwner>(System.IServiceProvider services, ILogger<TOwner> logger)
    {
        if (services.GetService<IWebMcpConfigurationProvider>() is null)
        {
            return Failure.From(WebMcpLog<TOwner>.NotRegistered(logger, nameof(IWebMcpConfigurationProvider)));
        }

        if (services.GetService<ISecretManagerProvider>() is null)
        {
            return Failure.From(WebMcpLog<TOwner>.NotRegistered(logger, nameof(ISecretManagerProvider)));
        }

        if (services.GetService<IEffectiveSettingsProvider>() is null)
        {
            return Failure.From(WebMcpLog<TOwner>.NotRegistered(logger, nameof(IEffectiveSettingsProvider)));
        }

        return Result.Succeeded();
    }
}
