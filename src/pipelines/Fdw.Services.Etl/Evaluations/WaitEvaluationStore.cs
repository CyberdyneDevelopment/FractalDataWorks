using Fdw.MessageLogging;
using Fdw.Services.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Pipelines;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// Reads and writes the level of evaluations on waiting runs an owner states (FDW-3161, FDW-3975). A write judges the level (see <see cref="WaitEvaluationValidator"/>), then what
/// only the data can say: the owner is a pipeline or schedule that exists. It then replaces the owner's level: Inherit retires the row, any other mode saves it.
/// </summary>
public sealed class WaitEvaluationStore : IWaitEvaluationStore
{
    // A level that states nothing is the mode Inherit; an owner that has no row is read as it.
    private const string InheritMode = "Inherit";

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly IPipelineConfigurationProvider _pipelines;
    private readonly IPipelineChangeRight _changeRight;
    private readonly ILogger<WaitEvaluationStore> _logger;
    private readonly WaitEvaluationRows _rows;

    /// <summary>Initializes a new instance of the <see cref="WaitEvaluationStore"/> class.</summary>
    /// <param name="gateways">Reaches the configuration database.</param>
    /// <param name="pipelines">Finds the pipelines.</param>
    /// <param name="changeRight">Judges who may change a pipeline.</param>
    /// <param name="logger">The logger.</param>
    public WaitEvaluationStore(IConfigurationGatewayProvider gateways, IPipelineConfigurationProvider pipelines, IPipelineChangeRight changeRight, ILogger<WaitEvaluationStore>? logger = null)
    {
        _gateways = gateways;
        _pipelines = pipelines;
        _changeRight = changeRight;
        _logger = logger ?? NullLogger<WaitEvaluationStore>.Instance;
        _rows = new WaitEvaluationRows(_logger.ForOwner<WaitEvaluationRows>());
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WaitEvaluationLevelPayload>> Read(string ownerKind, string? ownerName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(ownerKind))
            return Failure.From(WaitEvaluationLog<WaitEvaluationStore>.OwnerKindRequired(_logger));

        var gateway = _gateways.Get(PipelineTypes.ConfigurationConnection);
        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is null)
        {
            return gateway.PassUp<WaitEvaluationLevelPayload>();
        }

        var exists = await OwnerExists(gatewayValue, ownerKind, ownerName, cancellationToken).ConfigureAwait(false);
        if (!exists.IsSuccess)
        {
            return exists.PassUp<WaitEvaluationLevelPayload>();
        }

        var levels = await _rows.Levels(gatewayValue, cancellationToken).ConfigureAwait(false);
        if (!levels.HasSucceeded(out var levelsValue) || levelsValue is null)
        {
            return levels.PassUp<WaitEvaluationLevelPayload>();
        }

        var level = levelsValue.FirstOrDefault(row => WaitEvaluationRows.Owns(ownerKind, ownerName, row.OwnerKind, row.OwnerName));
        return Result<WaitEvaluationLevelPayload>.Succeeded(new WaitEvaluationLevelPayload { Mode = level is null ? InheritMode : level.Mode });
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WaitEvaluationLevelPayload>> Write(
        string ownerKind, string? ownerName, WaitEvaluationLevelPayload level, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(ownerKind))
            return Failure.From(WaitEvaluationLog<WaitEvaluationStore>.OwnerKindRequired(_logger));

        var judged = WaitEvaluationValidator.Check(ownerKind, level, _logger);
        if (!judged.IsSuccess)
        {
            return judged.PassUp<WaitEvaluationLevelPayload>();
        }

        var gateway = _gateways.Get(PipelineTypes.ConfigurationConnection);
        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is null)
        {
            return gateway.PassUp<WaitEvaluationLevelPayload>();
        }

        var owner = await OwnerExists(gatewayValue, ownerKind, ownerName, cancellationToken).ConfigureAwait(false);
        if (!owner.IsSuccess)
        {
            return owner.PassUp<WaitEvaluationLevelPayload>();
        }

        // A pipeline's level is a part of the pipeline (FDW-11040).
        if (string.Equals(ownerKind, WaitEvaluationOwners.Pipeline, StringComparison.Ordinal))
        {
            var permitted = await MayChangePipeline(ownerName!, cancellationToken).ConfigureAwait(false);
            if (!permitted.IsSuccess)
            {
                return permitted.PassUp<WaitEvaluationLevelPayload>();
            }
        }

        var written = await Replace(gatewayValue, ownerKind, ownerName, level, cancellationToken).ConfigureAwait(false);
        return !written.IsSuccess
            ? written.PassUp<WaitEvaluationLevelPayload>()
            : await Read(ownerKind, ownerName, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> MayChangePipeline(string name, CancellationToken cancellationToken)
    {
        var read = await _pipelines.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var pipelines) || pipelines is null) return read.PassUp();

        return pipelines.FirstOrDefault(pipeline => string.Equals(pipeline.Name, name, StringComparison.OrdinalIgnoreCase)) is { } named
            ? await _changeRight.MayChange(named.Id, named.Name, [named.Implementation], cancellationToken).ConfigureAwait(false)
            : Failure.From(WaitEvaluationLog<WaitEvaluationStore>.Refused(_logger, "owner", $"there is no pipeline {name}"));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> OwnerExists(IConfigurationGateway gateway, string ownerKind, string? ownerName, CancellationToken cancellationToken)
    {
        if (string.Equals(ownerKind, WaitEvaluationOwners.Server, StringComparison.Ordinal))
        {
            return Result.Succeeded();
        }

        if (string.IsNullOrWhiteSpace(ownerName))
        {
            return Failure.From(WaitEvaluationLog<WaitEvaluationStore>.Refused(_logger, "owner", $"a {ownerKind} is named"));
        }

        var names = await OwnerNames(gateway, ownerKind, cancellationToken).ConfigureAwait(false);
        if (!names.HasSucceeded(out var namesValue) || namesValue is null)
        {
            return names.PassUp();
        }

        return namesValue.Any(name => string.Equals(name, ownerName, StringComparison.OrdinalIgnoreCase))
            ? Result.Succeeded()
            : Failure.From(WaitEvaluationLog<WaitEvaluationStore>.NoSuchOwner(_logger, ownerKind, ownerName));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<string>>> OwnerNames(IConfigurationGateway gateway, string ownerKind, CancellationToken cancellationToken)
    {
        if (string.Equals(ownerKind, WaitEvaluationOwners.Pipeline, StringComparison.Ordinal))
        {
            var pipelines = await _pipelines.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            return !pipelines.HasSucceeded(out var pipelinesValue) || pipelinesValue is null
                ? pipelines.PassUp<IReadOnlyList<string>>()
                : Result<IReadOnlyList<string>>.Succeeded([.. pipelinesValue.Select(pipeline => pipeline.Name)]);
        }

        var schedules = await _rows.Active<ScheduleNameRecord>(gateway, WaitEvaluationRows.SchedulePath, WaitEvaluationRows.ScheduleContainer, cancellationToken).ConfigureAwait(false);
        return !schedules.HasSucceeded(out var schedulesValue) || schedulesValue is null
            ? schedules.PassUp<IReadOnlyList<string>>()
            : Result<IReadOnlyList<string>>.Succeeded([.. schedulesValue.Select(row => row.Name)]);
    }

    // The owner's old level is replaced: Inherit retires it, any other mode saves the new one over it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Replace(IConfigurationGateway gateway, string ownerKind, string? ownerName, WaitEvaluationLevelPayload level, CancellationToken cancellationToken)
    {
        var levels = await _rows.Levels(gateway, cancellationToken).ConfigureAwait(false);
        if (!levels.HasSucceeded(out var levelsValue) || levelsValue is null)
        {
            return levels.PassUp();
        }

        var old = levelsValue.FirstOrDefault(row => WaitEvaluationRows.Owns(ownerKind, ownerName, row.OwnerKind, row.OwnerName));
        var saved = await SaveLevel(gateway, ownerKind, ownerName, level, old, cancellationToken).ConfigureAwait(false);
        return saved.IsFailure
            ? saved.Caused(WaitEvaluationLog<WaitEvaluationStore>.NotWritten(_logger, ownerName is null ? ownerKind : string.Concat(ownerKind, ":", ownerName), saved.CurrentMessage))
            : saved;
    }

    // A level that states nothing has no row: Inherit retires the owner's.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> SaveLevel(
        IConfigurationGateway gateway, string ownerKind, string? ownerName, WaitEvaluationLevelPayload level, WaitEvaluationLevelRecord? old, CancellationToken cancellationToken)
    {
        var mode = WaitEvaluationModes.ByName(level.Mode!);
        if (mode.InheritsFromParent)
        {
            return old is null ? Result.Succeeded() : await WaitEvaluationRows.Retire(gateway, WaitEvaluationRows.LevelContainer, [old.Id], cancellationToken).ConfigureAwait(false);
        }

        var row = new WaitEvaluationLevelRecord { Id = old is null ? Guid.CreateVersion7() : old.Id, OwnerKind = ownerKind, OwnerName = ownerName, Mode = mode.Name };
        return (await gateway.Execute<ConfigurationWriteResult>(
            new ConfigurationSaveCommand<WaitEvaluationLevelRecord>(row, replacesCurrent: true), WaitEvaluationRows.Target(WaitEvaluationRows.LevelContainer), cancellationToken).ConfigureAwait(false)).WithoutValue();
    }
}
