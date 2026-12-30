using Fdw.Services.Etl.Content;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Transformations;
using Fdw.Data.Transformations.Configuration;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Calculations.Abstractions.Runtime;
using Fdw.Services.Calculations.Abstractions.Sets;
using Fdw.Services.Calculations.Abstractions.Trees;
using Fdw.Services.Calculations.Compilation;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Transforms;

/// <summary>
/// Turns the Built Transformations that the Compute stages of a pipeline name into compiled calculations, once, when the run
/// starts.
/// </summary>
/// <remarks>
/// Why the run resolves them up front, as it does the chains of field mappings: a stage runs per record and cannot reach the
/// Transformation domain, and a Transformation that no longer resolves, is not a Built transformation, leaves an input
/// unmapped or does not compile fails the run before any record moves, naming the stage. Nothing is skipped and no limit is
/// assumed: the three calculation limits come from settings the platform states, and a missing one fails the run.
/// The stages inside the paths of a Branch are searched too, however deeply they nest. A disabled stage is not searched,
/// because it never runs.
/// </remarks>
public static class BuiltCalculationResolver
{
    /// <summary>The operation name of a Compute stage.</summary>
    public const string ComputeOperation = "Compute";

    /// <summary>Resolves and compiles the calculations of the Compute stages of <paramref name="stages"/>.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="stages">The stages searched, and the stages inside their paths; null for a pipeline with no stages.</param>
    /// <param name="transformations">The Transformation provider; needed only when some stage is a Compute stage.</param>
    /// <param name="settings">The settings provider the calculation limits are read from; needed only when some stage is a Compute stage.</param>
    /// <param name="logger">The logger the refusals are written to.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>The compiled calculations by stage id (empty when no stage is a Compute stage), or the failure naming the stage.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<BuiltCompilation>> Resolve<TOwner>(
        IEnumerable<PipelineTransformConfiguration>? stages,
        ITransformationConfigurationProvider? transformations,
        IEffectiveSettingsProvider? settings,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
        => ResolveStarted(stages, transformations, settings, logger, null, cancellationToken);

    // The same, for a run that carries the content it was started with (FDW-11040): each transformation read is compared with it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<BuiltCompilation>> ResolveStarted<TOwner>(
        IEnumerable<PipelineTransformConfiguration>? stages,
        ITransformationConfigurationProvider? transformations,
        IEffectiveSettingsProvider? settings,
        ILogger<TOwner> logger,
        RunContentList? started,
        CancellationToken cancellationToken)
    {
        var resolution = new BuiltCalculationResolution(transformations, settings, logger.ForOwner<BuiltCalculationResolution>()) { Started = started };
        if (await ResolveStages(stages, null, resolution, cancellationToken).ConfigureAwait(false) is { } failure)
        {
            return failure.PassUp<BuiltCompilation>();
        }

        ComputeLog<TOwner>.CalculationsCompiled(logger, resolution.Compiled.Count + resolution.CompiledSets.Count);
        return Result<BuiltCompilation>.Succeeded(new BuiltCompilation(resolution.Compiled, resolution.CompiledSets));
    }

    private static async Task<Result?> ResolveStages(
        IEnumerable<PipelineTransformConfiguration>? stages,
        string? parentName,
        BuiltCalculationResolution resolution,
        CancellationToken cancellationToken)
    {
        if (stages is null)
        {
            return null;
        }

        foreach (var stage in stages.Where(candidate => candidate.IsEnabled))
        {
            var stageName = parentName is null ? stage.Name : string.Concat(parentName, ".", stage.Name);
            if (string.Equals(stage.OperationType, ComputeOperation, StringComparison.OrdinalIgnoreCase))
            {
                var resolved = await ResolveStage(stageName, stage, resolution, cancellationToken).ConfigureAwait(false);
                if (!resolved.IsSuccess)
                {
                    return resolved;
                }
            }
        }

        return null;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> ResolveStage(
        string stageName,
        PipelineTransformConfiguration stage,
        BuiltCalculationResolution resolution,
        CancellationToken cancellationToken)
    {
        var built = await FindBuilt(stageName, stage, resolution, cancellationToken).ConfigureAwait(false);
        if (!built.HasSucceeded(out var builtValue))
        {
            return built.PassUp();
        }

        if (builtValue!.TableOutputs.Count > 0)
        {
            return await BuiltSetResolver.Resolve(stageName, stage, builtValue!, resolution, cancellationToken).ConfigureAwait(false);
        }

        var members = BuiltSetResolver.CheckRecordMode(stageName, stage, builtValue!, resolution.Logger);
        if (!members.IsSuccess)
        {
            return members;
        }

        var inputs = CheckInputs(stageName, stage, builtValue!, resolution.Logger);
        if (!inputs.IsSuccess)
        {
            return inputs;
        }

        var limits = await ReadLimits(stageName, resolution, cancellationToken).ConfigureAwait(false);
        if (!limits.HasSucceeded(out var limitsValue))
        {
            return limits.PassUp();
        }

        var array = BuiltTransformationConverter.ToArray(builtValue!, limitsValue!, resolution.Logger);
        var compiled = !array.HasSucceeded(out var arrayValue)
            ? array.PassUp<CompiledCalculation>()
            : new CalculationCompiler().Compile(arrayValue!, limitsValue!, allowDateTimeResults: true);
        if (!compiled.HasSucceeded(out var compiledValue))
        {
            ComputeLog<BuiltCalculationResolution>.CalculationRefused(resolution.Logger, stageName, builtValue!.Name);
            return compiled.PassUp();
        }

        resolution.Compiled[stage.Id] = compiledValue!;
        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<BuiltTransformationConfiguration>> FindBuilt(
        string stageName,
        PipelineTransformConfiguration stage,
        BuiltCalculationResolution resolution,
        CancellationToken cancellationToken)
    {
        if (stage.ComputeTransformationId is not { } id)
        {
            return Failure.From(ComputeLog<BuiltCalculationResolution>.TransformationNotStated(resolution.Logger, stageName));
        }

        if (resolution.Transformations is null)
        {
            return Failure.From(ComputeLog<BuiltCalculationResolution>.TransformationProviderMissing(resolution.Logger, stageName));
        }

        // Record-only: a build uses the transformation's operations, not its description; it needs no DescriptionLanguage (FDW-10803). The level and caller are unchanged.
        // A failed read is passed up with its own code; only a transformation that is not there answers TransformationMissing (FDW-8952).
        var read = (await resolution.Transformations.Get(id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(ComputeLog<BuiltCalculationResolution>.TransformationMissing(resolution.Logger, stageName, id)));
        if (!read.HasSucceeded(out var readValue))
        {
            return read.PassUp<BuiltTransformationConfiguration>();
        }

        var found = readValue!;
        if (resolution.Started?.Holds(found, stageName, resolution.Logger) is { IsSuccess: false } changed)
        {
            return changed.PassUp<BuiltTransformationConfiguration>();
        }

        return found is BuiltTransformationConfiguration built
            ? Result<BuiltTransformationConfiguration>.Succeeded(built)
            : Failure.From(
                ComputeLog<BuiltCalculationResolution>.TransformationNotBuilt(resolution.Logger, stageName, found.Name, found.Implementation));
    }

    // Every input the transformation declares must have a field mapped to it, and every mapping must name a declared input.
    [ReturnsResultCodeRange(20605, 20606)]
    private static Result CheckInputs(
        string stageName,
        PipelineTransformConfiguration stage,
        BuiltTransformationConfiguration built,
        ILogger<BuiltCalculationResolution> logger)
    {
        foreach (var declared in built.Inputs)
        {
            if (!stage.ComputeInputs.Any(mapped => string.Equals(mapped.InputName, declared.Name, StringComparison.Ordinal)))
            {
                return Failure.From(ComputeLog<BuiltCalculationResolution>.InputNotMapped(logger, stageName, declared.Name, built.Name));
            }
        }

        foreach (var mapped in stage.ComputeInputs)
        {
            if (!built.Inputs.Any(declared => string.Equals(declared.Name, mapped.InputName, StringComparison.Ordinal)))
            {
                return Failure.From(ComputeLog<BuiltCalculationResolution>.InputNotDeclared(logger, stageName, mapped.InputName, built.Name));
            }
        }

        return Result.Succeeded();
    }

    // The limits are stated by the platform's settings. They are read once per run, the first time a Compute stage needs them.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<CalculationLimits>> ReadLimits(string stageName, BuiltCalculationResolution resolution, CancellationToken cancellationToken)
    {
        if (resolution.Limits is not null)
        {
            return Result<CalculationLimits>.Succeeded(resolution.Limits);
        }

        if (resolution.Settings is null)
        {
            return Failure.From(ComputeLog<BuiltCalculationResolution>.SettingsProviderMissing(resolution.Logger, stageName));
        }

        var read = await CalculationLimitSettings.Read(resolution.Settings, resolution.Logger, cancellationToken).ConfigureAwait(false);
        if (read.HasSucceeded(out var readValue))
        {
            resolution.Limits = readValue;
        }

        return read;
    }

    // The limits on the rows of a calculation set are read like the others: once per run, from settings the platform states.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<SetLimits>> ReadSetLimits(string stageName, BuiltCalculationResolution resolution, CancellationToken cancellationToken)
    {
        if (resolution.SetLimits is not null)
        {
            return Result<SetLimits>.Succeeded(resolution.SetLimits);
        }

        if (resolution.Settings is null)
        {
            return Failure.From(ComputeLog<BuiltCalculationResolution>.SettingsProviderMissing(resolution.Logger, stageName));
        }

        var read = await CalculationLimitSettings.ReadSet(resolution.Settings, resolution.Logger, cancellationToken).ConfigureAwait(false);
        if (read.HasSucceeded(out var readValue))
        {
            resolution.SetLimits = readValue;
        }

        return read;
    }
}
