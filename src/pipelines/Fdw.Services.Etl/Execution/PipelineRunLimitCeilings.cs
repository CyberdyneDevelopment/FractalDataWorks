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
    /// <summary>Reads the ceilings in force for a run's tenant from the settings.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="settings">The settings the ceilings are resolved from.</param>
    /// <param name="tenantId">The tenant the run belongs to.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The ceilings, or the refusal naming the first setting that is not a positive number.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<PipelineRunLimitCeilings>> Read<TOwner>(IEffectiveSettingsProvider settings, Guid tenantId, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var runSeconds = await Positive(settings, logger, SettingDefinitions.InteractiveMaxRunSecondsCeiling, tenantId, cancellationToken).ConfigureAwait(false);
        if (!runSeconds.HasSucceeded(out var runSecondsValue))
            return runSeconds.PassUp<PipelineRunLimitCeilings>();

        var steps = await Positive(settings, logger, SettingDefinitions.InteractiveMaxStepsCeiling, tenantId, cancellationToken).ConfigureAwait(false);
        return !steps.HasSucceeded(out var stepsValue)
            ? steps.PassUp<PipelineRunLimitCeilings>()
            : Result<PipelineRunLimitCeilings>.Succeeded(new PipelineRunLimitCeilings(runSecondsValue, stepsValue));
    }

    // A ceiling that must be a positive number: one that cannot be read answers the read's own failure (FDW-8119), one nobody states or that is not positive the refusal that names it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<int>> Positive<TOwner>(IEffectiveSettingsProvider settings, ILogger<TOwner> logger, string settingName, Guid tenantId, CancellationToken cancellationToken)
    {
        var read = await settings.Read<int>(settingName, tenantId, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
            return read.PassUp<int>();

        return stated.TryGetValue(out var ceiling) && ceiling > 0
            ? Result<int>.Succeeded(ceiling)
            : Failure.From(PipelineRunLog<TOwner>.AtOnceCeilingNotSet(logger, settingName));
    }

    /// <summary>Judges what a pipeline states against the ceilings in force.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="pipelineName">The pipeline.</param>
    /// <param name="maxRunSeconds">The time limit the pipeline states, or null when it states none.</param>
    /// <param name="maxSteps">The step limit the pipeline states, or null when it states none.</param>
    /// <param name="ceilings">The ceilings in force.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success, or a failure for each value above its ceiling.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result Judge<TOwner>(string pipelineName, int? maxRunSeconds, int? maxSteps, PipelineRunLimitCeilings ceilings, ILogger<TOwner> logger)
    {
        var refusals = new System.Collections.Generic.List<Fdw.Messages.IGenericMessage>();
        if (maxRunSeconds is { } seconds && seconds > ceilings.MaxRunSeconds)
            refusals.Add(PipelineRunLog<TOwner>.LimitAboveCeiling(logger, pipelineName, "MaxRunSeconds", seconds, ceilings.MaxRunSeconds));

        if (maxSteps is { } steps && steps > ceilings.MaxSteps)
            refusals.Add(PipelineRunLog<TOwner>.LimitAboveCeiling(logger, pipelineName, "MaxSteps", steps, ceilings.MaxSteps));

        return refusals.Count == 0 ? Result.Succeeded() : Failure.From(refusals);
    }
}
