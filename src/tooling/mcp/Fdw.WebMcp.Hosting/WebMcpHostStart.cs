using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.WebMcp.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.WebMcp.Hosting;

/// <summary>
/// Reads the host's WebMCP settings when the host starts and resolves the declared tools against its route table; a host whose settings cannot be read does not start (FDW-9110).
/// </summary>
/// <remarks>
/// Why a hosted service and not Initialize: Initialize is synchronous, so a read there blocks a thread on the configuration store. A web host starts its server after every other hosted
/// service, so the tools are resolved before the first request, and every route the host maps before it starts is in the table, whatever the order of its Initialize calls. A host whose
/// Initialize did not run has no table and serves no WebMCP, so nothing is read for it: this is also why the services are looked up here and not asked for by the constructor.
/// </remarks>
internal sealed class WebMcpHostStart : IHostedService
{
    private readonly WebMcpRouteTable _routes;
    private readonly IServiceProvider _services;
    private readonly ILogger<WebMcpHostStart> _logger;

    /// <summary>Initializes a new instance of the <see cref="WebMcpHostStart"/> class.</summary>
    /// <param name="routes">The route table Initialize set.</param>
    /// <param name="services">The host's services.</param>
    /// <param name="logger">The logger.</param>
    public WebMcpHostStart(WebMcpRouteTable routes, IServiceProvider services, ILogger<WebMcpHostStart>? logger = null)
    {
        _routes = routes;
        _services = services;
        _logger = logger ?? NullLogger<WebMcpHostStart>.Instance;
    }

    /// <summary>Reads the settings and resolves the tools before the host listens.</summary>
    /// <param name="cancellationToken">The host's start token.</param>
    /// <returns>A task that ends when the tools are resolved.</returns>
    /// <exception cref="WebMcpStartRefusedException">The settings could not be read; the messages say why.</exception>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_routes.Endpoints is not { } endpoints)
        {
            return;
        }

        var settings = await _services.GetRequiredService<WebMcpHostSettingsReader>().Read(cancellationToken).ConfigureAwait(false);
        if (!settings.HasSucceeded(out var settingsValue) || settingsValue is not { } resolved)
        {
            throw new WebMcpStartRefusedException(nameof(WebMcpHostStart), settings.WithoutValue());
        }

        var registry = _services.GetRequiredService<WebMcpToolRegistry>();
        registry.Resolve(
            DeclaredWebMcpTools.Declarations,
            endpoints.DataSources.SelectMany(static source => source.Endpoints).ToList(),
            resolved.SchemaMaxDepth,
            _logger.ForOwner<WebMcpHosting>());
        WebMcpLog<WebMcpHostStart>.ToolsResolved(_logger, WebMcpHosting.ScriptPath, registry.Tools.Count);
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
