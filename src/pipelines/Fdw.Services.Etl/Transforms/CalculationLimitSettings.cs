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
    /// <summary>Reads the two limits on the rows of a calculation set.</summary>
    /// <param name="settings">The settings the limits are resolved from.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The limits, or the refusal naming the first setting that is not a positive number.</returns>
    public static IGenericResult<SetLimits> ReadSet(IEffectiveSettingsProvider settings, ILogger logger)
    {
        var rows = Positive(settings, logger, SettingDefinitions.MaxSetOutputRows);
        if (rows.IsFailure)
            return rows.ToNewResult<SetLimits>();

        var lookups = Positive(settings, logger, SettingDefinitions.MaxSetLookupRows);
        return lookups.IsFailure
            ? lookups.ToNewResult<SetLimits>()
            : GenericResult<SetLimits>.Success(new SetLimits(rows.Value, lookups.Value));
    }

    /// <summary>Reads the three limit settings.</summary>
    /// <param name="settings">The settings the limits are resolved from.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The limits, or the refusal naming the first setting that is not a positive number.</returns>
    public static IGenericResult<CalculationLimits> Read(IEffectiveSettingsProvider settings, ILogger logger)
    {
        var results = Positive(settings, logger, SettingDefinitions.MaxCalculationResults);
        if (results.IsFailure)
            return results.ToNewResult<CalculationLimits>();

        var nodes = Positive(settings, logger, SettingDefinitions.MaxCalculationNodes);
        if (nodes.IsFailure)
            return nodes.ToNewResult<CalculationLimits>();

        var depth = Positive(settings, logger, SettingDefinitions.MaxCalculationDepth);
        return depth.IsFailure
            ? depth.ToNewResult<CalculationLimits>()
            : GenericResult<CalculationLimits>.Success(new CalculationLimits(results.Value, nodes.Value, depth.Value));
    }

    // A limit that must be a positive number: one that cannot be read answers the read's own failure (FDW-8119), one nobody states or that is not positive the refusal that names it.
    private static IGenericResult<int> Positive(IEffectiveSettingsProvider settings, ILogger logger, string settingName)
    {
        var read = settings.Read<int>(settingName);
        if (read.IsFailure || read.Value is not { } stated)
            return read.ToNewResult<int>();

        return stated.TryGetValue(out var limit) && limit > 0
            ? GenericResult<int>.Success(limit)
            : GenericResult<int>.Failure(ComputeLog.LimitSettingMissing(logger, settingName));
    }
}
