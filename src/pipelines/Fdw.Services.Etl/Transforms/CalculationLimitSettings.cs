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
    /// <summary>
    /// The 1.8.0 synchronous form of <c>ReadSet</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<SetLimits> ReadSet(IEffectiveSettingsProvider settings, ILogger logger)
        => ReadSet(settings, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>Reads the two limits on the rows of a calculation set, awaiting each setting (FDW-9102).</summary>
    /// <param name="settings">The settings the limits are resolved from.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The limits, or the refusal naming the first setting that is not a positive number.</returns>
    public static async Task<IGenericResult<SetLimits>> ReadSet(IEffectiveSettingsProvider settings, ILogger logger, CancellationToken cancellationToken = default)
    {
        var rows = await Positive(settings, logger, SettingDefinitions.MaxSetOutputRows, cancellationToken).ConfigureAwait(false);
        if (rows.IsFailure)
            return rows.ToNewResult<SetLimits>();

        var lookups = await Positive(settings, logger, SettingDefinitions.MaxSetLookupRows, cancellationToken).ConfigureAwait(false);
        return lookups.IsFailure
            ? lookups.ToNewResult<SetLimits>()
            : GenericResult<SetLimits>.Success(new SetLimits(rows.Value, lookups.Value));
    }

    /// <summary>
    /// The 1.8.0 synchronous form of <c>Read</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<CalculationLimits> Read(IEffectiveSettingsProvider settings, ILogger logger)
        => Read(settings, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>Reads the three limit settings, awaiting each (FDW-9102).</summary>
    /// <param name="settings">The settings the limits are resolved from.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The limits, or the refusal naming the first setting that is not a positive number.</returns>
    public static async Task<IGenericResult<CalculationLimits>> Read(IEffectiveSettingsProvider settings, ILogger logger, CancellationToken cancellationToken = default)
    {
        var results = await Positive(settings, logger, SettingDefinitions.MaxCalculationResults, cancellationToken).ConfigureAwait(false);
        if (results.IsFailure)
            return results.ToNewResult<CalculationLimits>();

        var nodes = await Positive(settings, logger, SettingDefinitions.MaxCalculationNodes, cancellationToken).ConfigureAwait(false);
        if (nodes.IsFailure)
            return nodes.ToNewResult<CalculationLimits>();

        var depth = await Positive(settings, logger, SettingDefinitions.MaxCalculationDepth, cancellationToken).ConfigureAwait(false);
        return depth.IsFailure
            ? depth.ToNewResult<CalculationLimits>()
            : GenericResult<CalculationLimits>.Success(new CalculationLimits(results.Value, nodes.Value, depth.Value));
    }

    private static async Task<IGenericResult<int>> Positive(IEffectiveSettingsProvider settings, ILogger logger, string settingName, CancellationToken cancellationToken)
    {
        var read = await settings.Read<int>(settingName, null, null, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } stated)
            return read.ToNewResult<int>();

        return stated.TryGetValue(out var limit) && limit > 0
            ? GenericResult<int>.Success(limit)
            : GenericResult<int>.Failure(ComputeLog.LimitSettingMissing(logger, settingName));
    }
}
