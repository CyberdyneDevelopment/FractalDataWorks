using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration.Endpoints.Logging;
using Fdw.Data.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Configuration.Endpoints;

/// <summary>
/// Base endpoint for getting a specific configuration instance with all values.
/// </summary>
/// <remarks>
/// Only the marked containers of the platform store are read (<see cref="ConfigurationInstanceMark"/>). A value is masked when the owning
/// configuration type declares its member <see cref="SecretValueAttribute"/>, and by nothing else: a column whose name only looks secret
/// is not masked by its name (FDW-3002). The owning type comes from <see cref="ConfigurationTypeOf"/>; a container whose type is not
/// declared answers <c>InstanceTypeNotDeclared</c> and none of its values is returned.
/// </remarks>
public abstract class GetConfigurationInstanceEndpointBase : Endpoint<GetConfigurationInstanceRequest, ConfigurationInstanceDetailResponse>
{
    private const string SecretMask = "********";

    private static readonly HashSet<string> SystemFields = new(StringComparer.OrdinalIgnoreCase)
        { "Id", "Name", "Type", "ServiceType", "CreatedAt", "ModifiedAt" };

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
    private readonly ILogger<GetConfigurationInstanceEndpointBase> _logger;

    /// <summary>Initializes a new instance of the endpoint.</summary>
    protected GetConfigurationInstanceEndpointBase(
        IConfigurationGatewayProvider configurationGateways,
        IConfigurationContainerLookup containerLookup,
        ILogger<GetConfigurationInstanceEndpointBase> logger)
    {
        _configurationGateways = configurationGateways;
        _containerLookup = containerLookup;
        _logger = logger ?? NullLogger<GetConfigurationInstanceEndpointBase>.Instance;
    }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/configuration/instances/{Category}/{Name}");
        Policies("configurations:read");
        Summary(s =>
        {
            s.Summary = "Get configuration instance details";
            s.Description = "Returns detailed configuration values for a specific instance.";
        });
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(GetConfigurationInstanceRequest req, CancellationToken ct)
    {
        ConfigurationEndpointLog<GetConfigurationInstanceEndpointBase>.GettingInstance(_logger, req.Category, req.Name);

        var declared = _containerLookup.ByCategory(req.Category);
        if (!declared.HasSucceeded(out var containers) || containers is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(declared, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (containers.Count == 0)
        {
            ConfigurationEndpointLog<GetConfigurationInstanceEndpointBase>.NoCategoryTypes(_logger, req.Category);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(ConfigurationEndpointLog<GetConfigurationInstanceEndpointBase>.GetConfigurationInstanceNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var selected = ConfigurationInstanceContainers.Of(containers, _logger);
        if (!selected.HasSucceeded(out var marked) || marked is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(selected, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (marked.Count == 0)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(ConfigurationEndpointLog<GetConfigurationInstanceEndpointBase>.CategoryHasNoInstanceContainer(_logger, req.Category)), HttpContext)).ConfigureAwait(false);
            return;
        }

        Result<ConfigurationInstanceDetailResponse?> found;
        try
        {
            found = await FindInstanceDetail(req, marked, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            ConfigurationEndpointLog<GetConfigurationInstanceEndpointBase>.TableQueryFailed(_logger, ex, req.Category, $"instance {req.Name}");
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(ConfigurationEndpointLog<GetConfigurationInstanceEndpointBase>.GetConfigurationInstanceFaulted(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!found.HasSucceeded(out var foundValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(found, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (foundValue is { } detail)
        {
            await Send.OkAsync(detail, ct).ConfigureAwait(false);
            return;
        }

        ConfigurationEndpointLog<GetConfigurationInstanceEndpointBase>.InstanceNotFound(_logger, req.Name, req.Category);
        await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(ConfigurationEndpointLog<GetConfigurationInstanceEndpointBase>.GetConfigurationInstanceNotFound2(_logger)), HttpContext)).ConfigureAwait(false);
    }

    /// <summary>The configuration type that owns the rows of <paramref name="container"/>, whose secret members are masked.</summary>
    /// <param name="container">A container that holds configurations of its own.</param>
    /// <returns>The owning type, or a failure when the container does not declare one.</returns>
    /// <remarks>
    /// A data container does not yet carry the configuration type it stores, so no container declares one here and every container
    /// answers <c>InstanceTypeNotDeclared</c>: without the type nothing says which of its values are secret, so none is returned.
    /// A derived endpoint that knows a container's type returns it.
    /// </remarks>
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected virtual Result<Type> ConfigurationTypeOf(IDataContainer container)
        => Failure.From(ConfigurationEndpointLog<GetConfigurationInstanceEndpointBase>.InstanceTypeNotDeclared(_logger, container.Parent.Name, container.Name));

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ConfigurationInstanceDetailResponse?>> FindInstanceDetail(
        GetConfigurationInstanceRequest req,
        List<IDataContainer> containers,
        CancellationToken ct)
    {
        foreach (var container in containers)
        {
            try
            {
                var read = await ReadInstance(req, container, ct).ConfigureAwait(false);
                if (!read.HasSucceeded(out var instance) || instance is not null)
                    return read;
            }
            catch (Exception ex)
            {
                ConfigurationEndpointLog<GetConfigurationInstanceEndpointBase>.TableQueryFailed(_logger, ex, container.Name, $"instance {req.Name}");
                throw;
            }
        }

        return Result<ConfigurationInstanceDetailResponse?>.NoValue();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ConfigurationInstanceDetailResponse?>> ReadInstance(
        GetConfigurationInstanceRequest req, IDataContainer container, CancellationToken ct)
    {
        var result = await ConfigurationInstanceContainers.CurrentRows(Gateway, container, req.Name, _logger, ct).ConfigureAwait(false);
        if (!result.HasSucceeded(out var rows))
            return result.PassUp<ConfigurationInstanceDetailResponse?>();

        if (rows?.FirstOrDefault() is not { } record)
            return Result<ConfigurationInstanceDetailResponse?>.NoValue();

        var owner = ConfigurationTypeOf(container);
        if (!owner.HasSucceeded(out var ownerValue))
            return owner.PassUp<ConfigurationInstanceDetailResponse?>();
        if (ownerValue is not { } ownerType)
            return Failure.From(ConfigurationEndpointLog<GetConfigurationInstanceEndpointBase>.InstanceTypeNotDeclared(_logger, container.Parent.Name, container.Name));

        var read = ConfigurationInstanceRow.Read(record, container, _logger);
        if (!read.HasSucceeded(out var instance) || instance is null)
            return read.PassUp<ConfigurationInstanceDetailResponse?>();

        return Result<ConfigurationInstanceDetailResponse?>.Succeeded(new ConfigurationInstanceDetailResponse
        {
            Id = instance.Id,
            Name = instance.Name,
            ServiceType = instance.ServiceType,
            Category = req.Category,
            Values = ExtractValues(record, SecretMembers(ownerType)),
            CreatedAt = instance.CreatedAt,
            ModifiedAt = instance.ModifiedAt
        });
    }

    /// <summary>The row's values with each value of a declared secret member masked.</summary>
    /// <param name="record">The stored row.</param>
    /// <param name="secretMembers">The names of the owning type's members that carry <see cref="SecretValueAttribute"/>.</param>
    /// <returns>The values, system fields left out.</returns>
    private static Dictionary<string, object?> ExtractValues(Dictionary<string, object?> record, HashSet<string> secretMembers)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        foreach (var kvp in record)
        {
            if (SystemFields.Contains(kvp.Key))
            {
                continue;
            }

            values[kvp.Key] = secretMembers.Contains(kvp.Key) && kvp.Value is not null ? SecretMask : kvp.Value;
        }

        return values;
    }

    /// <summary>The names of the public instance properties of <paramref name="ownerType"/> that carry <see cref="SecretValueAttribute"/>.</summary>
    /// <param name="ownerType">The owning configuration type.</param>
    /// <returns>The member names, compared ignoring case as the row's columns are.</returns>
    /// <remarks>Whether a member is secret is decided by the attribute alone, inherited from a base class too, never by its name (FDW-3002).</remarks>
    private static HashSet<string> SecretMembers(Type ownerType)
        => new HashSet<string>(
            ownerType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => Attribute.IsDefined(property, typeof(SecretValueAttribute), inherit: true))
                .Select(property => property.Name),
            StringComparer.OrdinalIgnoreCase);
}
