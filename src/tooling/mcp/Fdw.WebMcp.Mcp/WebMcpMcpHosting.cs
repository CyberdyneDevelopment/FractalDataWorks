using System.Collections.Generic;
using System.Text.Json;
using Fdw.Collections;
using Fdw.Results;
using Fdw.WebMcp.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Protocol;

namespace Fdw.WebMcp.Mcp;

/// <summary>
/// Serves this host's WebMCP tool catalogue to headless agents over MCP: registers an MCP server over
/// HTTP and maps it at <see cref="McpPath"/>.
/// </summary>
/// <remarks>
/// <para>
/// WebMCP tools are registered through <c>document.modelContext</c>, so they exist only inside a
/// browser page. An agent without a page -- a terminal session, a background job -- cannot call one.
/// This maps the same catalogue onto MCP over HTTP, so both kinds of agent drive the same endpoints.
/// ONE catalogue, two transports: the tool list and every tool's schema come from the registry
/// <see cref="WebMcpHosting"/> fills, which is what <c>webmcp.js</c> is rendered from.
/// </para>
/// <para>
/// A tool call goes to the tool's own route at the host's own address, carrying the calling agent's
/// <c>Authorization</c> header, so authentication and authorization are whatever that route already
/// does. Where the address comes from is the source the host's WebMcp row names (FDW-5721): the
/// address the process listens on, or a fixed one. A host whose row names none does not start, and
/// one whose source gives no address is stopped once it has started, rather than failing on its
/// first tool call. It is never the request's Host header.
/// </para>
/// <para>
/// Initialize maps the endpoint and reads nothing: the settings are read when the host starts and
/// before it listens (FDW-9110), as <see cref="WebMcpHosting"/>'s are.
/// </para>
/// </remarks>
[PlatformServiceProvider(ServiceCategory = "WebMcpMcp")]
public sealed class WebMcpMcpHosting
{
    /// <summary>The path the MCP endpoint is served on.</summary>
    public const string McpPath = "/mcp";

    /// <summary>Phase 1a: nothing to configure; the settings are read when the host starts.</summary>
    /// <param name="builder">The host application builder.</param>
    /// <param name="loggerFactory">Optional logger factory for startup diagnostics.</param>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    /// <returns>The builder, for chaining.</returns>
    [ReturnsResultCodes]
    public static Result<IHostApplicationBuilder> Configure(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
        => Result<IHostApplicationBuilder>.Succeeded(builder);

    /// <summary>Phase 1b: registers the MCP server, its catalogue and its tool invoker.</summary>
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

        var services = builder.Services;
        services.TryAddSingleton<WebMcpMcpCatalog>();
        services.TryAddSingleton<WebMcpToolInvoker>();
        services.TryAddSingleton<WebMcpSelfAddressResolver>();
        services.TryAddSingleton<WebMcpMcpRoute>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, WebMcpMcpStart>());
        // Needed to forward the calling agent's identity to the tool's own route.
        services.AddHttpContextAccessor();
        services.AddHttpClient(WebMcpToolInvoker.ClientName);
        services.AddMcpServer()
            .WithHttpTransport()
            // Handlers rather than pre-built tools: the registry is resolved against the route table
            // when the host starts, which is after registration, so a tool list captured here
            // would always be empty.
            // The list follows the caller: each tool is offered only to a caller its route admits.
            .WithListToolsHandler(async (context, cancellationToken) => new ListToolsResult
            {
                Tools = await context.Services!.GetRequiredService<WebMcpMcpCatalog>()
                    .ToolsFor(context.Services!.GetRequiredService<IHttpContextAccessor>().HttpContext, cancellationToken)
                    .ConfigureAwait(false),
            })
            .WithCallToolHandler(async (context, cancellationToken) =>
                await context.Services!.GetRequiredService<WebMcpToolInvoker>()
                    .Invoke(context.Params!.Name, (IReadOnlyDictionary<string, JsonElement>?)context.Params.Arguments, cancellationToken)
                    .ConfigureAwait(false));

        McpBridgeLog<WebMcpMcpHosting>.Registered(loggerFactory?.CreateLogger<WebMcpMcpHosting>() ?? NullLogger<WebMcpMcpHosting>.Instance);
        return Result<IHostApplicationBuilder>.Succeeded(builder);
    }

    /// <summary>
    /// Phase 2: checks that the host has what the bridge is served from and maps the MCP endpoint. The
    /// settings are read when the host starts; see the remarks on this type.
    /// </summary>
    /// <param name="host">The built host.</param>
    /// <param name="loggerFactory">Optional logger factory.</param>
    /// <param name="force">Run regardless of the skip flag and whether the phase has already run.</param>
    /// <param name="defer">Claim the phase without running it: the collect skips it and the next explicit call runs it.</param>
    /// <returns>The host, or a failure naming what stops the endpoint from being served.</returns>
    [ReturnsResultCodes(60002, 61006, 91010)]
    public static Result<IHost> Initialize(IHost host, ILoggerFactory? loggerFactory = null, bool force = false, bool defer = false)
    {
        // Why: defer is the host claiming this phase to run at a position it chooses.
        // Stateless, so there is no flag to set - returning is the whole of it.
        if (defer)
        {
            return Result<IHost>.Succeeded(host);
        }

        ILogger<WebMcpMcpHosting> logger = loggerFactory?.CreateLogger<WebMcpMcpHosting>() ?? NullLogger<WebMcpMcpHosting>.Instance;
        if (host is not IEndpointRouteBuilder endpoints)
        {
            return Failure.From(McpBridgeLog<WebMcpMcpHosting>.NoRouteTable(logger, host.GetType().Name));
        }

        var required = WebMcpHosting.RequireServices(host.Services, logger);
        if (!required.IsSuccess)
        {
            return required.PassUp<IHost>();
        }

        endpoints.MapMcp(McpPath);
        host.Services.GetRequiredService<WebMcpMcpRoute>().IsMapped = true;
        McpBridgeLog<WebMcpMcpHosting>.Mapped(logger, McpPath);
        return Result<IHost>.Succeeded(host);
    }
}
