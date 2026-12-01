using Fdw.Services.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Pipelines;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// Reads the level of evaluations on waiting runs the host is configured with (FDW-3161, FDW-3975): the level the server, each pipeline and each schedule states. A pipeline or
/// schedule with no level row states nothing and inherits. Nothing else is assumed: a server that states no level, a level that names a mode that is not an option, or
/// a level whose pipeline or schedule does not exist fails the read and names what is wrong. The evaluations themselves are attached to the owners as evaluation types and
/// are read by the evaluation source.
/// </summary>
public sealed class WaitEvaluationSource : IWaitEvaluationSource
{
    // A level that states nothing takes the level above it: the mode named Inherit. That is what having no row means, not a stand-in for a value that is missing.
    private const string InheritMode = "Inherit";

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger _logger;
    private readonly WaitEvaluationRows _rows;

    /// <summary>Initializes a new instance of the <see cref="WaitEvaluationSource"/> class.</summary>
    /// <param name="scopes">Opens the scope the configuration is read in.</param>
    /// <param name="logger">The logger.</param>
    public WaitEvaluationSource(IServiceScopeFactory scopes, ILogger<WaitEvaluationSource>? logger = null)
    {
        _scopes = scopes;
        _logger = logger ?? NullLogger<WaitEvaluationSource>.Instance;
        _rows = new WaitEvaluationRows(_logger);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<WaitEvaluationConfiguration>> Read(CancellationToken cancellationToken = default)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            using (new SystemAuthenticationContextScope(scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>()))
            {
                return await ReadAll(scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task<IGenericResult<WaitEvaluationConfiguration>> ReadAll(IServiceProvider services, CancellationToken cancellationToken)
    {
        var gateway = services.GetRequiredService<IConfigurationGatewayProvider>().Get(PipelineTypes.ConfigurationConnection);
        if (gateway.IsFailure || gateway.Value is null)
        {
            return gateway.ToNewResult<WaitEvaluationConfiguration>();
        }

        var rows = await _rows.Levels(gateway.Value, cancellationToken).ConfigureAwait(false);
        if (rows.IsFailure || rows.Value is null)
        {
            return rows.ToNewResult<WaitEvaluationConfiguration>();
        }

        var stated = rows.Value.ToDictionary(row => Key(row.OwnerKind, Owned(row.OwnerName)), row => row, StringComparer.Ordinal);
        return await Configuration(services.GetRequiredService<IPipelineConfigurationProvider>(), gateway.Value, stated, cancellationToken).ConfigureAwait(false);
    }

    // The three levels, and the proof that every owner a level names exists.
    private async Task<IGenericResult<WaitEvaluationConfiguration>> Configuration(
        IPipelineConfigurationProvider pipelineProvider, IConfigurationGateway gateway, Dictionary<string, WaitEvaluationLevelRecord> stated, CancellationToken cancellationToken)
    {
        var pipelines = await PipelineLevels(pipelineProvider, stated, cancellationToken).ConfigureAwait(false);
        if (pipelines.IsFailure || pipelines.Value is null)
        {
            return pipelines.ToNewResult<WaitEvaluationConfiguration>();
        }

        var schedules = await ScheduleLevels(gateway, stated, cancellationToken).ConfigureAwait(false);
        if (schedules.IsFailure || schedules.Value is null)
        {
            return schedules.ToNewResult<WaitEvaluationConfiguration>();
        }

        var server = ServerLevel(stated);
        if (server.IsFailure || server.Value is null)
        {
            return server.ToNewResult<WaitEvaluationConfiguration>();
        }

        var owned = OwnersExist(stated, pipelines.Value, schedules.Value);
        return owned.IsFailure
            ? owned.ToNewResult<WaitEvaluationConfiguration>()
            : GenericResult<WaitEvaluationConfiguration>.Success(new WaitEvaluationConfiguration(server.Value, pipelines.Value, schedules.Value));
    }

    private static string Key(string kind, string name) => string.Concat(kind, "/", name).ToUpperInvariant();

    // The server's level has no owner name; the empty text names that, it does not stand in for a name that is missing.
    private static string Owned(string? ownerName) => ownerName is null ? string.Empty : ownerName;

    // The server states its level in a row of its own and must state one; it has no level above it, so Inherit is not a mode it can take.
    private IGenericResult<WaitEvaluationLayer> ServerLevel(Dictionary<string, WaitEvaluationLevelRecord> stated)
    {
        if (!stated.TryGetValue(Key(WaitEvaluationOwners.Server, string.Empty), out var row))
        {
            return GenericResult<WaitEvaluationLayer>.Failure(WaitEvaluationLog.ServerLevelMissing(_logger, null));
        }

        var mode = WaitEvaluationModes.ByName(row.Mode);
        return ReferenceEquals(mode, WaitEvaluationModes.NotFound) || mode.InheritsFromParent
            ? GenericResult<WaitEvaluationLayer>.Failure(WaitEvaluationLog.ServerLevelMissing(_logger, row.Mode))
            : Level(WaitEvaluationOwners.Server, row.Mode);
    }

    private IGenericResult<WaitEvaluationLayer> Level(string owner, string modeName) =>
        ReferenceEquals(WaitEvaluationModes.ByName(modeName), WaitEvaluationModes.NotFound)
            ? GenericResult<WaitEvaluationLayer>.Failure(WaitEvaluationLog.ModeUnknown(_logger, owner, modeName))
            : GenericResult<WaitEvaluationLayer>.Success(new WaitEvaluationLayer(owner, WaitEvaluationModes.ByName(modeName)));

    // Every pipeline has a level: the one its row states, or Inherit when it has no row.
    private async Task<IGenericResult<Dictionary<string, WaitEvaluationLayer>>> PipelineLevels(
        IPipelineConfigurationProvider pipelines, Dictionary<string, WaitEvaluationLevelRecord> stated, CancellationToken cancellationToken)
    {
        var all = await pipelines.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        return all.IsFailure || all.Value is null
            ? all.ToNewResult<Dictionary<string, WaitEvaluationLayer>>()
            : Levels(WaitEvaluationOwners.Pipeline, all.Value.Select(pipeline => pipeline.Name), stated);
    }

    private async Task<IGenericResult<Dictionary<string, WaitEvaluationLayer>>> ScheduleLevels(
        IConfigurationGateway gateway, Dictionary<string, WaitEvaluationLevelRecord> stated, CancellationToken cancellationToken)
    {
        var names = await _rows.Active<ScheduleNameRecord>(gateway, WaitEvaluationRows.SchedulePath, WaitEvaluationRows.ScheduleContainer, cancellationToken).ConfigureAwait(false);
        return names.IsFailure || names.Value is null
            ? names.ToNewResult<Dictionary<string, WaitEvaluationLayer>>()
            : Levels(WaitEvaluationOwners.Schedule, names.Value.Select(row => row.Name), stated);
    }

    private IGenericResult<Dictionary<string, WaitEvaluationLayer>> Levels(string kind, IEnumerable<string> names, Dictionary<string, WaitEvaluationLevelRecord> stated)
    {
        var levels = new Dictionary<string, WaitEvaluationLayer>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            var mode = stated.TryGetValue(Key(kind, name), out var row) ? row.Mode : InheritMode;
            var level = Level(string.Concat(kind, ":", name), mode);
            if (level.IsFailure || level.Value is null)
            {
                return level.ToNewResult<Dictionary<string, WaitEvaluationLayer>>();
            }

            levels[name] = level.Value;
        }

        return GenericResult<Dictionary<string, WaitEvaluationLayer>>.Success(levels);
    }

    // A level whose owner is not a pipeline or a schedule that exists would never apply; it fails the read instead of lying unused.
    private IGenericResult OwnersExist(Dictionary<string, WaitEvaluationLevelRecord> stated, Dictionary<string, WaitEvaluationLayer> pipelines, Dictionary<string, WaitEvaluationLayer> schedules)
    {
        foreach (var row in stated.Values)
        {
            var owner = Owned(row.OwnerName);
            // A kind no option holds names no owner to look for, as it never did.
            var kind = WaitEvaluationOwnerKinds.ByName(row.OwnerKind);
            var exists = ReferenceEquals(kind, WaitEvaluationOwnerKinds.NotFound) || kind.OwnerExists(owner, pipelines, schedules);
            if (!exists)
            {
                return GenericResult.Failure(WaitEvaluationLog.OwnerUnknown(_logger, "level", row.OwnerKind, owner));
            }
        }

        return GenericResult.Success();
    }
}
