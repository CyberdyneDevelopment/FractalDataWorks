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
    private readonly ILogger _logger;
    private readonly WaitEvaluationRows _rows;

    /// <summary>Initializes a new instance of the <see cref="WaitEvaluationStore"/> class.</summary>
    /// <param name="gateways">Reaches the configuration database.</param>
    /// <param name="pipelines">Finds the pipelines.</param>
    /// <param name="logger">The logger.</param>
    public WaitEvaluationStore(IConfigurationGatewayProvider gateways, IPipelineConfigurationProvider pipelines, ILogger<WaitEvaluationStore>? logger = null)
    {
        _gateways = gateways;
        _pipelines = pipelines;
        _logger = logger ?? NullLogger<WaitEvaluationStore>.Instance;
        _rows = new WaitEvaluationRows(_logger);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<WaitEvaluationLevelPayload>> Read(string ownerKind, string? ownerName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(ownerKind))
            return GenericResult<WaitEvaluationLevelPayload>.Failure(WaitEvaluationLog.OwnerKindRequired(_logger));

        var gateway = _gateways.Get(PipelineTypes.ConfigurationConnection);
        if (gateway.IsFailure || gateway.Value is null)
        {
            return gateway.ToNewResult<WaitEvaluationLevelPayload>();
        }

        var exists = await OwnerExists(gateway.Value, ownerKind, ownerName, cancellationToken).ConfigureAwait(false);
        if (exists.IsFailure)
        {
            return exists.ToNewResult<WaitEvaluationLevelPayload>();
        }

        var levels = await _rows.Levels(gateway.Value, cancellationToken).ConfigureAwait(false);
        if (levels.IsFailure || levels.Value is null)
        {
            return levels.ToNewResult<WaitEvaluationLevelPayload>();
        }

        var level = levels.Value.FirstOrDefault(row => WaitEvaluationRows.Owns(ownerKind, ownerName, row.OwnerKind, row.OwnerName));
        return GenericResult<WaitEvaluationLevelPayload>.Success(new WaitEvaluationLevelPayload { Mode = level is null ? InheritMode : level.Mode });
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<WaitEvaluationLevelPayload>> Write(
        string ownerKind, string? ownerName, WaitEvaluationLevelPayload level, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(ownerKind))
            return GenericResult<WaitEvaluationLevelPayload>.Failure(WaitEvaluationLog.OwnerKindRequired(_logger));

        var judged = WaitEvaluationValidator.Check(ownerKind, level, _logger);
        if (judged.IsFailure)
        {
            return judged.ToNewResult<WaitEvaluationLevelPayload>();
        }

        var gateway = _gateways.Get(PipelineTypes.ConfigurationConnection);
        if (gateway.IsFailure || gateway.Value is null)
        {
            return gateway.ToNewResult<WaitEvaluationLevelPayload>();
        }

        var owner = await OwnerExists(gateway.Value, ownerKind, ownerName, cancellationToken).ConfigureAwait(false);
        if (owner.IsFailure)
        {
            return owner.ToNewResult<WaitEvaluationLevelPayload>();
        }

        var written = await Replace(gateway.Value, ownerKind, ownerName, level, cancellationToken).ConfigureAwait(false);
        return written.IsFailure
            ? written.ToNewResult<WaitEvaluationLevelPayload>()
            : await Read(ownerKind, ownerName, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IGenericResult> OwnerExists(IConfigurationGateway gateway, string ownerKind, string? ownerName, CancellationToken cancellationToken)
    {
        if (string.Equals(ownerKind, WaitEvaluationOwners.Server, StringComparison.Ordinal))
        {
            return GenericResult.Success();
        }

        if (string.IsNullOrWhiteSpace(ownerName))
        {
            return GenericResult.Failure(WaitEvaluationLog.Refused(_logger, "owner", $"a {ownerKind} is named"));
        }

        var names = await OwnerNames(gateway, ownerKind, cancellationToken).ConfigureAwait(false);
        if (names.IsFailure || names.Value is null)
        {
            return names;
        }

        return names.Value.Any(name => string.Equals(name, ownerName, StringComparison.OrdinalIgnoreCase))
            ? GenericResult.Success()
            : GenericResult.Failure(WaitEvaluationLog.NoSuchOwner(_logger, ownerKind, ownerName));
    }

    private async Task<IGenericResult<IReadOnlyList<string>>> OwnerNames(IConfigurationGateway gateway, string ownerKind, CancellationToken cancellationToken)
    {
        if (string.Equals(ownerKind, WaitEvaluationOwners.Pipeline, StringComparison.Ordinal))
        {
            var pipelines = await _pipelines.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            return pipelines.IsFailure || pipelines.Value is null
                ? pipelines.ToNewResult<IReadOnlyList<string>>()
                : GenericResult<IReadOnlyList<string>>.Success([.. pipelines.Value.Select(pipeline => pipeline.Name)]);
        }

        var schedules = await _rows.Active<ScheduleNameRecord>(gateway, WaitEvaluationRows.SchedulePath, WaitEvaluationRows.ScheduleContainer, cancellationToken).ConfigureAwait(false);
        return schedules.IsFailure || schedules.Value is null
            ? schedules.ToNewResult<IReadOnlyList<string>>()
            : GenericResult<IReadOnlyList<string>>.Success([.. schedules.Value.Select(row => row.Name)]);
    }

    // The owner's old level is replaced: Inherit retires it, any other mode saves the new one over it.
    private async Task<IGenericResult> Replace(IConfigurationGateway gateway, string ownerKind, string? ownerName, WaitEvaluationLevelPayload level, CancellationToken cancellationToken)
    {
        var levels = await _rows.Levels(gateway, cancellationToken).ConfigureAwait(false);
        if (levels.IsFailure || levels.Value is null)
        {
            return levels;
        }

        var old = levels.Value.FirstOrDefault(row => WaitEvaluationRows.Owns(ownerKind, ownerName, row.OwnerKind, row.OwnerName));
        var saved = await SaveLevel(gateway, ownerKind, ownerName, level, old, cancellationToken).ConfigureAwait(false);
        return saved.IsFailure
            ? GenericResult.Failure(WaitEvaluationLog.NotWritten(_logger, ownerName is null ? ownerKind : string.Concat(ownerKind, ":", ownerName), saved.CurrentMessage))
            : saved;
    }

    // A level that states nothing has no row: Inherit retires the owner's.
    private static async Task<IGenericResult> SaveLevel(
        IConfigurationGateway gateway, string ownerKind, string? ownerName, WaitEvaluationLevelPayload level, WaitEvaluationLevelRecord? old, CancellationToken cancellationToken)
    {
        var mode = WaitEvaluationModes.ByName(level.Mode!);
        if (mode.InheritsFromParent)
        {
            return old is null ? GenericResult.Success() : await WaitEvaluationRows.Retire(gateway, WaitEvaluationRows.LevelContainer, [old.Id], cancellationToken).ConfigureAwait(false);
        }

        var row = new WaitEvaluationLevelRecord { Id = old is null ? Guid.CreateVersion7() : old.Id, OwnerKind = ownerKind, OwnerName = ownerName, Mode = mode.Name };
        return await gateway.Execute<ConfigurationWriteResult>(
            new ConfigurationSaveCommand<WaitEvaluationLevelRecord>(row, replacesCurrent: true), WaitEvaluationRows.Target(WaitEvaluationRows.LevelContainer), cancellationToken).ConfigureAwait(false);
    }
}
