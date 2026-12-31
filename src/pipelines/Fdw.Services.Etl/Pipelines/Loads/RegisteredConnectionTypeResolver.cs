using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ConnectionTypes = Fdw.Services.Connections.ConnectionTypes;

namespace Fdw.Services.Etl.Pipelines.Loads;

/// <summary>
/// Finds a connection's type the way the capabilities endpoint does: the connection's configuration names its
/// implementation, and the registered connection types answer for it (FDW-1109).
/// </summary>
public sealed class RegisteredConnectionTypeResolver : IConnectionTypeResolver
{
    private const string Owner = "the load's connection capability check";

    private readonly IConnectionConfigurationProvider? _configurations;
    private readonly ILogger<Graphs.GraphPipeline> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RegisteredConnectionTypeResolver"/> class.
    /// </summary>
    /// <param name="configurations">The connection configuration provider, or <see langword="null"/> when the pipeline was built without one.</param>
    /// <param name="logger">The logger.</param>
    public RegisteredConnectionTypeResolver(IConnectionConfigurationProvider? configurations, ILogger<Graphs.GraphPipeline>? logger = null)
    {
        _configurations = configurations;
        _logger = logger ?? NullLogger<Graphs.GraphPipeline>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IConnectionType>> ForConnection(Guid connectionId, CancellationToken cancellationToken = default)
    {
        if (_configurations is null)
            return Failure.From(PipelineRunLog<Graphs.GraphPipeline>.LoadServiceMissing(_logger, Owner, "connection configuration provider"));

        // Record-only: the type is read from the connection's Implementation, not its description; it needs no DescriptionLanguage (FDW-10803). The level and caller are unchanged.
        var configuration = await _configurations.Get(connectionId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!configuration.HasSucceeded(out var configurationValue))
            return configuration.PassUp<IConnectionType>();

        var type = ConnectionTypes.ByName(configurationValue!.Implementation);
        return ReferenceEquals(type, ConnectionTypes.NotFound)
            ? Failure.From(PipelineRunLog<Graphs.GraphPipeline>.LoadTargetUnusable(
                _logger, Owner, configurationValue.Name, $"its connection type '{configurationValue.Implementation}' is not registered"))
            : Result<IConnectionType>.Succeeded(type);
    }
}
