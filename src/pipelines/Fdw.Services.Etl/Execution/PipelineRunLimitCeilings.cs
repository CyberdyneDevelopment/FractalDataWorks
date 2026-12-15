using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The ceilings in force on a run's time and steps (FDW-6141): the most a pipeline may state, read from the settings when a run starts.
/// </summary>
/// <param name="MaxRunSeconds">The most seconds a pipeline may state.</param>
/// <param name="MaxSteps">The most steps a pipeline may state.</param>
/// <remarks>
/// The ceilings belong to the Interactive pipeline type and are judged only for a pipeline of that type (an ETL Graph pipeline may rightly state hours): a Graph pipeline's own
/// stated limits have no ceiling unless its type declares one, and a Graph child started at once is bounded by its parent's limits (<c>PipelineRunTimeAndStepLimits.ForChild</c>).
/// A ceiling is a setting, never a clamp: a row above it is refused at the save, and a stored value above the ceiling in force now (someone lowered the setting after the row was
/// saved) refuses the run, with a code naming the pipeline, the value and the ceiling; a run is never started with a silently lowered limit.
/// </remarks>
public sealed record PipelineRunLimitCeilings(int MaxRunSeconds, int MaxSteps)
{
    /// <summary>
    /// The 1.8.0 synchronous form of <c>Read</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<PipelineRunLimitCeilings> Read(IEffectiveSettingsProvider settings, Guid tenantId, ILogger logger)
        => Read(settings, tenantId, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>Reads the ceilings in force for a run's tenant from the settings.</summary>
    /// <param name="settings">The settings the ceilings are resolved from.</param>
    /// <param name="tenantId">The tenant the run belongs to.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The ceilings, or the refusal naming the first setting that is not a positive number.</returns>
    public static async Task<IGenericResult<PipelineRunLimitCeilings>> Read(IEffectiveSettingsProvider settings, Guid tenantId, ILogger logger, CancellationToken cancellationToken = default)
    {
        var runSeconds = await Positive(settings, logger, SettingDefinitions.InteractiveMaxRunSecondsCeiling, tenantId, cancellationToken).ConfigureAwait(false);
        if (runSeconds.IsFailure)
            return runSeconds.ToNewResult<PipelineRunLimitCeilings>();

        var steps = await Positive(settings, logger, SettingDefinitions.InteractiveMaxStepsCeiling, tenantId, cancellationToken).ConfigureAwait(false);
        return steps.IsFailure
            ? steps.ToNewResult<PipelineRunLimitCeilings>()
            : GenericResult<PipelineRunLimitCeilings>.Success(new PipelineRunLimitCeilings(runSeconds.Value, steps.Value));
    }

    // A ceiling that must be a positive number: one that cannot be read answers the read's own failure (FDW-8119), one nobody states or that is not positive the refusal that names it.
    private static async Task<IGenericResult<int>> Positive(IEffectiveSettingsProvider settings, ILogger logger, string settingName, Guid tenantId, CancellationToken cancellationToken)
    {
        var read = await settings.Read<int>(settingName, tenantId, null, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } stated)
            return read.ToNewResult<int>();

        return stated.TryGetValue(out var ceiling) && ceiling > 0
            ? GenericResult<int>.Success(ceiling)
            : GenericResult<int>.Failure(PipelineRunLog.AtOnceCeilingNotSet(logger, settingName));
    }

    /// <summary>Judges what a pipeline states against the ceilings in force.</summary>
    /// <param name="pipelineName">The pipeline.</param>
    /// <param name="maxRunSeconds">The time limit the pipeline states, or null when it states none.</param>
    /// <param name="maxSteps">The step limit the pipeline states, or null when it states none.</param>
    /// <param name="ceilings">The ceilings in force.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success, or a failure for each value above its ceiling.</returns>
    public static IGenericResult Judge(string pipelineName, int? maxRunSeconds, int? maxSteps, PipelineRunLimitCeilings ceilings, ILogger logger)
    {
        var refusals = new System.Collections.Generic.List<Fdw.Messages.IGenericMessage>();
        if (maxRunSeconds is { } seconds && seconds > ceilings.MaxRunSeconds)
            refusals.Add(PipelineRunLog.LimitAboveCeiling(logger, pipelineName, "MaxRunSeconds", seconds, ceilings.MaxRunSeconds));

        if (maxSteps is { } steps && steps > ceilings.MaxSteps)
            refusals.Add(PipelineRunLog.LimitAboveCeiling(logger, pipelineName, "MaxSteps", steps, ceilings.MaxSteps));

        return refusals.Count == 0 ? GenericResult.Success() : GenericResult.Failure(refusals);
    }
}
