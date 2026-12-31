using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration.Endpoints.Logging;
using Fdw.Data.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Conventions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Configuration.Endpoints;

/// <summary>
/// Base endpoint for listing configuration instances with optional category filter.
/// </summary>
public abstract class ListConfigurationInstancesEndpointBase : Endpoint<ListConfigurationInstancesRequest, List<ConfigurationInstanceSummaryResponse>>
{
    private readonly IConfigurationGatewayProvider _configurationGateways;

    private static string PlatformConfigurationConnection => PlatformConnection.Name;

    // The platform's own rows are read through the configuration gateway onto that store, never the request-facing
    // Main gateway (FDW-1068): Main runs whatever data store a request names, and these rows are not a request's to name.
    private IDataGateway Gateway
    {
        get
        {
            var found = _configurationGateways.Get(PlatformConfigurationConnection);
            return found.HasSucceeded(out var foundValue) && foundValue is { } gateway
                ? gateway
                : throw new InvalidOperationException(
                    $"No configuration gateway is available for connection '{PlatformConfigurationConnection}'. It must be declared in the host's configurationSchema.json. Reason: {found.NoValueReason().Message}",
                    new UnsuccessfulResultException(found.PassUp()));
        }
    }
    private readonly IConfigurationContainerLookup _containerLookup;
    private readonly ILogger<ListConfigurationInstancesEndpointBase> _logger;

    /// <summary>Initializes a new instance of the endpoint.</summary>
    protected ListConfigurationInstancesEndpointBase(
        IConfigurationGatewayProvider configurationGateways,
        IConfigurationContainerLookup containerLookup,
        ILogger<ListConfigurationInstancesEndpointBase> logger)
    {
        _configurationGateways = configurationGateways;
        _containerLookup = containerLookup;
        _logger = logger ?? NullLogger<ListConfigurationInstancesEndpointBase>.Instance;
    }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/configuration/instances");
        Policies("configurations:read");
        Summary(s =>
        {
            s.Summary = "List configuration instances";
            s.Description = "Returns the configuration instances of the platform store, optionally filtered by category.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(ListConfigurationInstancesRequest req, CancellationToken ct)
    {
        ConfigurationEndpointLog<ListConfigurationInstancesEndpointBase>.ListingInstances(_logger, req.Category ?? LogPlaceholders.Null);

        var declared = string.IsNullOrEmpty(req.Category) ? _containerLookup.All() : _containerLookup.ByCategory(req.Category);
        if (!declared.HasSucceeded(out var declaredValue) || declaredValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(declared, HttpContext)).ConfigureAwait(false);
            return;
        }

        var marked = ConfigurationInstanceContainers.Of(declaredValue, _logger);
        if (!marked.HasSucceeded(out var containers) || containers is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(marked, HttpContext)).ConfigureAwait(false);
            return;
        }

        Result<List<ConfigurationInstanceSummaryResponse>> queried;
        try
        {
            queried = await QueryInstances(containers, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            ConfigurationEndpointLog<ListConfigurationInstancesEndpointBase>.TableQueryFailed(_logger, ex, "configuration", "listing instances");
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(ConfigurationEndpointLog<ListConfigurationInstancesEndpointBase>.ListConfigurationInstancesFaulted(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!queried.HasSucceeded(out var instances) || instances is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(queried, HttpContext)).ConfigureAwait(false);
            return;
        }

        ConfigurationEndpointLog<ListConfigurationInstancesEndpointBase>.InstancesRetrieved(_logger, instances.Count);
        await Send.OkAsync(
            instances.OrderBy(i => i.Category, StringComparer.Ordinal)
                .ThenBy(i => i.Name, StringComparer.Ordinal).ToList(), ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<ConfigurationInstanceSummaryResponse>>> QueryInstances(
        List<IDataContainer> containers,
        CancellationToken ct)
    {
        var instances = new List<ConfigurationInstanceSummaryResponse>();

        foreach (var container in containers)
        {
            try
            {
                var result = await ConfigurationInstanceContainers.CurrentRows(Gateway, container, name: null, _logger, ct).ConfigureAwait(false);
                if (!result.HasSucceeded(out var rows))
                    return result.PassUp<List<ConfigurationInstanceSummaryResponse>>();

                foreach (var row in rows ?? [])
                {
                    var read = ConfigurationInstanceRow.Read(row, container, _logger);
                    if (!read.HasSucceeded(out var instance) || instance is null)
                        return read.PassUp<List<ConfigurationInstanceSummaryResponse>>();

                    instances.Add(MapToSummary(instance, container));
                }
            }
            catch (Exception ex)
            {
                ConfigurationEndpointLog<ListConfigurationInstancesEndpointBase>.TableQueryFailed(_logger, ex, container.Name, "configuration instances");
                throw;
            }
        }

        return Result<List<ConfigurationInstanceSummaryResponse>>.Succeeded(instances);
    }

    private static ConfigurationInstanceSummaryResponse MapToSummary(ConfigurationInstanceRow row, IDataContainer container)
    {
        return new ConfigurationInstanceSummaryResponse
        {
            Id = row.Id,
            Name = row.Name,
            ServiceType = row.ServiceType,
            Category = container.Parent.Name,
            CreatedAt = row.CreatedAt,
            ModifiedAt = row.ModifiedAt
        };
    }
}
