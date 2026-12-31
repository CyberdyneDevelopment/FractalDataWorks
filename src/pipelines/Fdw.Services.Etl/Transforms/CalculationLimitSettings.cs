using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.Sets;
using Fdw.Services.Calculations.Abstractions.Trees;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Transforms;

/// <summary>
/// Reads the limits on a calculation (how many results, pieces and levels) from the platform's settings.
/// </summary>
/// <remarks>
/// One reader for every place that checks or runs a calculation, so a run and a save refuse the same formulas. A limit that
/// is not set to a positive number is a refusal that names the setting, never a made-up value.
/// </remarks>
public static class CalculationLimitSettings
{
    /// <summary>Reads the two limits on the rows of a calculation set, awaiting each setting (FDW-9102).</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="settings">The settings the limits are resolved from.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The limits, or the refusal naming the first setting that is not a positive number.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<SetLimits>> ReadSet<TOwner>(IEffectiveSettingsProvider settings, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var rows = await Positive(settings, logger, SettingDefinitions.MaxSetOutputRows, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue))
            return rows.PassUp<SetLimits>();

        var lookups = await Positive(settings, logger, SettingDefinitions.MaxSetLookupRows, cancellationToken).ConfigureAwait(false);
        return !lookups.HasSucceeded(out var lookupsValue)
            ? lookups.PassUp<SetLimits>()
            : Result<SetLimits>.Succeeded(new SetLimits(rowsValue, lookupsValue));
    }

    /// <summary>Reads the three limit settings, awaiting each (FDW-9102).</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="settings">The settings the limits are resolved from.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The limits, or the refusal naming the first setting that is not a positive number.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<CalculationLimits>> Read<TOwner>(IEffectiveSettingsProvider settings, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var results = await Positive(settings, logger, SettingDefinitions.MaxCalculationResults, cancellationToken).ConfigureAwait(false);
        if (!results.HasSucceeded(out var resultsValue))
            return results.PassUp<CalculationLimits>();

        var nodes = await Positive(settings, logger, SettingDefinitions.MaxCalculationNodes, cancellationToken).ConfigureAwait(false);
        if (!nodes.HasSucceeded(out var nodesValue))
            return nodes.PassUp<CalculationLimits>();

        var depth = await Positive(settings, logger, SettingDefinitions.MaxCalculationDepth, cancellationToken).ConfigureAwait(false);
        return !depth.HasSucceeded(out var depthValue)
            ? depth.PassUp<CalculationLimits>()
            : Result<CalculationLimits>.Succeeded(new CalculationLimits(resultsValue, nodesValue, depthValue));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<int>> Positive<TOwner>(IEffectiveSettingsProvider settings, ILogger<TOwner> logger, string settingName, CancellationToken cancellationToken)
    {
        var read = await settings.Read<int>(settingName, null, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
            return read.PassUp<int>();

        return stated.TryGetValue(out var limit) && limit > 0
            ? Result<int>.Succeeded(limit)
            : Failure.From(ComputeLog<TOwner>.LimitSettingMissing(logger, settingName));
    }
}
