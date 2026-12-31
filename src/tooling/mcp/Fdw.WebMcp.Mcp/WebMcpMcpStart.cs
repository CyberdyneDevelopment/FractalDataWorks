using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.WebMcp.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.WebMcp.Mcp;

/// <summary>
/// Checks, when the host starts, that the MCP bridge can reach the host's own routes: a host whose WebMcp row gives no source for its own address does not start, and one whose source
/// gives no address is stopped once it has started (FDW-9110).
/// </summary>
/// <remarks>
/// Why a hosted service and not Initialize: the source is in the host's WebMCP settings, and Initialize is synchronous, so a read there blocks a thread on the configuration store. A web
/// host starts its server after every other hosted service, so a refusal here comes before any tool call: a bridge that cannot reach its own routes would accept the call and have nowhere to
/// send it.
/// </remarks>
internal sealed class WebMcpMcpStart : IHostedService
{
    private readonly WebMcpMcpRoute _route;
    private readonly IServiceProvider _services;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly ILogger<WebMcpMcpStart> _logger;

    /// <summary>Initializes a new instance of the <see cref="WebMcpMcpStart"/> class.</summary>
    /// <param name="route">Whether Initialize mapped the endpoint.</param>
    /// <param name="services">The host's services.</param>
    /// <param name="lifetime">Tells when the host has started, and stops it.</param>
    /// <param name="logger">The logger.</param>
    public WebMcpMcpStart(WebMcpMcpRoute route, IServiceProvider services, IHostApplicationLifetime lifetime, ILogger<WebMcpMcpStart>? logger = null)
    {
        _route = route;
        _services = services;
        _lifetime = lifetime;
        _logger = logger ?? NullLogger<WebMcpMcpStart>.Instance;
    }

    /// <summary>Reads the settings and checks the source of the host's own address before the host listens.</summary>
    /// <param name="cancellationToken">The host's start token.</param>
    /// <returns>A task that ends when the source is known.</returns>
    /// <exception cref="WebMcpStartRefusedException">The settings could not be read, or give no source; the messages say which.</exception>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_route.IsMapped)
        {
            return;
        }

        var settings = await _services.GetRequiredService<WebMcpHostSettingsReader>().Read(cancellationToken).ConfigureAwait(false);
        if (!settings.HasSucceeded(out var settingsValue) || settingsValue is not { } resolved)
        {
            throw new WebMcpStartRefusedException(nameof(WebMcpMcpStart), settings.WithoutValue());
        }

        if (resolved.SelfAddressSource is not { } source)
        {
            throw new WebMcpStartRefusedException(nameof(WebMcpMcpStart), Failure.From(McpBridgeLog<WebMcpMcpStart>.SelfAddressSourceMissing(_logger)));
        }

        // The address itself is not read here: the ListeningAddress source reads what Kestrel bound, and
        // Kestrel binds after this. It is read once the host has started.
        _lifetime.ApplicationStarted.Register(() => StopWithoutSelfAddress(resolved));
        McpBridgeLog<WebMcpMcpStart>.Serving(_logger, WebMcpMcpHosting.McpPath, source.Name);
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // Once the host has started: works out its own address, and stops the host when there is none.
    private void StopWithoutSelfAddress(WebMcpHostSettings settings)
    {
        var resolved = _services.GetRequiredService<WebMcpSelfAddressResolver>().Resolve(settings);
        if (resolved.HasSucceeded(out _))
        {
            return;
        }

        // The host has started, so nothing takes a result any more: the reason goes to the log and the host stops.
        resolved.LogAndEnd(_ => McpBridgeLog<WebMcpMcpStart>.StoppingWithoutSelfAddress(_logger, settings.SelfAddressSource?.Name ?? string.Empty,
            string.Join("; ", resolved.Messages.Select(static message => message.Message))));
        _lifetime.StopApplication();
    }
}
