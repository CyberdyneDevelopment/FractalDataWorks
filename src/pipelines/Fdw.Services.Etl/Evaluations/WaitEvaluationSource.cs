using Fdw.MessageLogging;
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
    private readonly ILogger<WaitEvaluationSource> _logger;
    private readonly WaitEvaluationRows _rows;

    /// <summary>Initializes a new instance of the <see cref="WaitEvaluationSource"/> class.</summary>
    /// <param name="scopes">Opens the scope the configuration is read in.</param>
    /// <param name="logger">The logger.</param>
    public WaitEvaluationSource(IServiceScopeFactory scopes, ILogger<WaitEvaluationSource>? logger = null)
    {
        _scopes = scopes;
        _logger = logger ?? NullLogger<WaitEvaluationSource>.Instance;
        _rows = new WaitEvaluationRows(_logger.ForOwner<WaitEvaluationRows>());
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WaitEvaluationConfiguration>> Read(CancellationToken cancellationToken = default)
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

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<WaitEvaluationConfiguration>> ReadAll(IServiceProvider services, CancellationToken cancellationToken)
    {
        var gateway = services.GetRequiredService<IConfigurationGatewayProvider>().Get(PipelineTypes.ConfigurationConnection);
        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is null)
        {
            return gateway.PassUp<WaitEvaluationConfiguration>();
        }

        var rows = await _rows.Levels(gatewayValue, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
        {
            return rows.PassUp<WaitEvaluationConfiguration>();
        }

        var stated = rowsValue.ToDictionary(row => Key(row.OwnerKind, Owned(row.OwnerName)), row => row, StringComparer.Ordinal);
        return await Configuration(services.GetRequiredService<IPipelineConfigurationProvider>(), gatewayValue, stated, cancellationToken).ConfigureAwait(false);
    }

    // The three levels, and the proof that every owner a level names exists.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<WaitEvaluationConfiguration>> Configuration(
        IPipelineConfigurationProvider pipelineProvider, IConfigurationGateway gateway, Dictionary<string, WaitEvaluationLevelRecord> stated, CancellationToken cancellationToken)
    {
        var pipelines = await PipelineLevels(pipelineProvider, stated, cancellationToken).ConfigureAwait(false);
        if (!pipelines.HasSucceeded(out var pipelinesValue) || pipelinesValue is null)
        {
            return pipelines.PassUp<WaitEvaluationConfiguration>();
        }

        var schedules = await ScheduleLevels(gateway, stated, cancellationToken).ConfigureAwait(false);
        if (!schedules.HasSucceeded(out var schedulesValue) || schedulesValue is null)
        {
            return schedules.PassUp<WaitEvaluationConfiguration>();
        }

        var server = ServerLevel(stated);
        if (!server.HasSucceeded(out var serverValue) || serverValue is null)
        {
            return server.PassUp<WaitEvaluationConfiguration>();
        }

        var owned = OwnersExist(stated, pipelinesValue, schedulesValue);
        return !owned.IsSuccess
            ? owned.PassUp<WaitEvaluationConfiguration>()
            : Result<WaitEvaluationConfiguration>.Succeeded(new WaitEvaluationConfiguration(serverValue, pipelinesValue, schedulesValue));
    }

    private static string Key(string kind, string name) => string.Concat(kind, "/", name).ToUpperInvariant();

    // The server's level has no owner name; the empty text names that, it does not stand in for a name that is missing.
    private static string Owned(string? ownerName) => ownerName is null ? string.Empty : ownerName;

    // The server states its level in a row of its own and must state one; it has no level above it, so Inherit is not a mode it can take.
    [ReturnsResultCodeRange(22152, 22153)]
    private Result<WaitEvaluationLayer> ServerLevel(Dictionary<string, WaitEvaluationLevelRecord> stated)
    {
        if (!stated.TryGetValue(Key(WaitEvaluationOwners.Server, string.Empty), out var row))
        {
            return Failure.From(WaitEvaluationLog<WaitEvaluationSource>.ServerLevelMissing(_logger, null));
        }

        var mode = WaitEvaluationModes.ByName(row.Mode);
        return ReferenceEquals(mode, WaitEvaluationModes.NotFound) || mode.InheritsFromParent
            ? Failure.From(WaitEvaluationLog<WaitEvaluationSource>.ServerLevelMissing(_logger, row.Mode))
            : Level(WaitEvaluationOwners.Server, row.Mode);
    }

    [ReturnsResultCodes(22153)]
    private Result<WaitEvaluationLayer> Level(string owner, string modeName) =>
        ReferenceEquals(WaitEvaluationModes.ByName(modeName), WaitEvaluationModes.NotFound)
            ? Failure.From(WaitEvaluationLog<WaitEvaluationSource>.ModeUnknown(_logger, owner, modeName))
            : Result<WaitEvaluationLayer>.Succeeded(new WaitEvaluationLayer(owner, WaitEvaluationModes.ByName(modeName)));

    // Every pipeline has a level: the one its row states, or Inherit when it has no row.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Dictionary<string, WaitEvaluationLayer>>> PipelineLevels(
        IPipelineConfigurationProvider pipelines, Dictionary<string, WaitEvaluationLevelRecord> stated, CancellationToken cancellationToken)
    {
        var all = await pipelines.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        return !all.HasSucceeded(out var allValue) || allValue is null
            ? all.PassUp<Dictionary<string, WaitEvaluationLayer>>()
            : Levels(WaitEvaluationOwners.Pipeline, allValue.Select(pipeline => pipeline.Name), stated);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Dictionary<string, WaitEvaluationLayer>>> ScheduleLevels(
        IConfigurationGateway gateway, Dictionary<string, WaitEvaluationLevelRecord> stated, CancellationToken cancellationToken)
    {
        var names = await _rows.Active<ScheduleNameRecord>(gateway, WaitEvaluationRows.SchedulePath, WaitEvaluationRows.ScheduleContainer, cancellationToken).ConfigureAwait(false);
        return !names.HasSucceeded(out var namesValue) || namesValue is null
            ? names.PassUp<Dictionary<string, WaitEvaluationLayer>>()
            : Levels(WaitEvaluationOwners.Schedule, namesValue.Select(row => row.Name), stated);
    }

    [ReturnsResultCodes(22153, 91010)]
    private Result<Dictionary<string, WaitEvaluationLayer>> Levels(string kind, IEnumerable<string> names, Dictionary<string, WaitEvaluationLevelRecord> stated)
    {
        var levels = new Dictionary<string, WaitEvaluationLayer>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            var mode = stated.TryGetValue(Key(kind, name), out var row) ? row.Mode : InheritMode;
            var level = Level(string.Concat(kind, ":", name), mode);
            if (!level.HasSucceeded(out var levelValue) || levelValue is null)
            {
                return level.PassUp<Dictionary<string, WaitEvaluationLayer>>();
            }

            levels[name] = levelValue;
        }

        return Result<Dictionary<string, WaitEvaluationLayer>>.Succeeded(levels);
    }

    // A level whose owner is not a pipeline or a schedule that exists would never apply; it fails the read instead of lying unused.
    [ReturnsResultCodes(22156)]
    private Result OwnersExist(Dictionary<string, WaitEvaluationLevelRecord> stated, Dictionary<string, WaitEvaluationLayer> pipelines, Dictionary<string, WaitEvaluationLayer> schedules)
    {
        foreach (var row in stated.Values)
        {
            var owner = Owned(row.OwnerName);
            // A kind no option holds names no owner to look for, as it never did.
            var kind = WaitEvaluationOwnerKinds.ByName(row.OwnerKind);
            var exists = ReferenceEquals(kind, WaitEvaluationOwnerKinds.NotFound) || kind.OwnerExists(owner, pipelines, schedules);
            if (!exists)
            {
                return Failure.From(WaitEvaluationLog<WaitEvaluationSource>.OwnerUnknown(_logger, "level", row.OwnerKind, owner));
            }
        }

        return Result.Succeeded();
    }
}
