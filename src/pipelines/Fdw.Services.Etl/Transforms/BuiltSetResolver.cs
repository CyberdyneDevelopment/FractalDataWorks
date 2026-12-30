using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Transformations;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.Runtime;
using Fdw.Services.Calculations.Sets;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Transforms;

/// <summary>
/// Checks a Compute stage against a Built transformation that reads and writes tables, and compiles it, when the run starts
/// (FDW-1231). Every binding the stage states has to match what the transformation declares; nothing is bound by default.
/// </summary>
internal static class BuiltSetResolver
{
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> Resolve(
        string stageName, PipelineTransformConfiguration stage, BuiltTransformationConfiguration built, BuiltCalculationResolution resolution, CancellationToken cancellationToken)
    {
        var checkedStage = Check(stageName, stage, built, resolution.Logger);
        if (!checkedStage.IsSuccess)
        {
            return checkedStage;
        }

        var limits = await BuiltCalculationResolver.ReadLimits(stageName, resolution, cancellationToken).ConfigureAwait(false);
        if (!limits.HasSucceeded(out var limitsValue))
        {
            return limits.PassUp();
        }

        var setLimits = await BuiltCalculationResolver.ReadSetLimits(stageName, resolution, cancellationToken).ConfigureAwait(false);
        if (!setLimits.HasSucceeded(out var setLimitsValue))
        {
            return setLimits.PassUp();
        }

        var definition = BuiltTransformationSetReader.ToDefinition(built, limitsValue!, resolution.Logger);
        var compiled = !definition.HasSucceeded(out var definitionValue)
            ? definition.PassUp<ICompiledCalculationSet>()
            : new CalculationSetCompiler().Compile(definitionValue!, limitsValue!, setLimitsValue!);
        if (!compiled.HasSucceeded(out var compiledValue))
        {
            ComputeLog<BuiltCalculationResolution>.CalculationRefused(resolution.Logger, stageName, built.Name);
            return compiled.PassUp();
        }

        resolution.CompiledSets[stage.Id] = compiledValue!;
        ComputeSetLog<BuiltCalculationResolution>.SetCompiled(resolution.Logger, stageName, built.Name, built.TableOutputs.Count);
        return Result.Succeeded();
    }

    // The stage's members for reading one record at a time do not apply to a transformation that writes tables.
    [ReturnsResultCodes(20627)]
    internal static Result CheckRecordMode(string stageName, PipelineTransformConfiguration stage, BuiltTransformationConfiguration built, ILogger<BuiltCalculationResolution> logger)
    {
        var stated = stage.ComputeTables.Count > 0 ? "table bindings" : stage.ComputeOutputs.Count > 0 ? "output routes" : stage.ComputeScalars.Count > 0 ? "single values" : stage.ComputeOnRowFailure is not null ? "onRowFailure" : null;
        return stated is null
            ? Result.Succeeded()
            : Failure.From(ComputeSetLog<BuiltCalculationResolution>.SetMemberInRecordMode(logger, stageName, stated, built.Name));
    }

    [ReturnsResultCodes(20633)]
    [ReturnsResultCodeRange(20620, 20626)]
    [ReturnsResultCodeRange(20636, 20640)]
    private static Result Check(string stageName, PipelineTransformConfiguration stage, BuiltTransformationConfiguration built, ILogger<BuiltCalculationResolution> logger)
    {
        if (built.Outputs.Count > 0)
        {
            return Failure.From(ComputeSetLog<BuiltCalculationResolution>.MixedOutputs(logger, built.Name));
        }

        if (stage.ComputeInputs.Count > 0)
        {
            return Failure.From(ComputeSetLog<BuiltCalculationResolution>.RecordMemberInSetMode(logger, stageName, "field inputs", built.Name));
        }

        var action = RowFailure(stageName, stage, logger);
        if (!action.IsSuccess)
        {
            return action;
        }

        var problem = Scalars(stageName, stage, built, logger);
        if (!problem.IsSuccess)
        {
            return problem;
        }

        var tables = Tables(stageName, stage, built, logger);
        return !tables.IsSuccess ? tables : Outputs(stageName, stage, built, logger);
    }

    // A failing row is the author's decision: the stage states it and the run never picks one.
    [ReturnsResultCodeRange(20639, 20640)]
    private static Result RowFailure(string stageName, PipelineTransformConfiguration stage, ILogger<BuiltCalculationResolution> logger)
    {
        if (string.IsNullOrWhiteSpace(stage.ComputeOnRowFailure))
        {
            return Failure.From(ComputeSetLog<BuiltCalculationResolution>.RowFailureNotStated(logger, stageName));
        }

        return RowFailureActions.IsKnown(stage.ComputeOnRowFailure)
            ? Result.Succeeded()
            : Failure.From(ComputeSetLog<BuiltCalculationResolution>.RowFailureUnknown(logger, stageName, stage.ComputeOnRowFailure));
    }

    [ReturnsResultCodeRange(20636, 20637)]
    private static Result Scalars(string stageName, PipelineTransformConfiguration stage, BuiltTransformationConfiguration built, ILogger<BuiltCalculationResolution> logger)
    {
        var missing = built.Inputs.FirstOrDefault(declared => !stage.ComputeScalars.Any(given => string.Equals(given.InputName, declared.Name, StringComparison.Ordinal)));
        if (missing is not null)
        {
            return Failure.From(ComputeSetLog<BuiltCalculationResolution>.ScalarNotGiven(logger, stageName, missing.Name, built.Name));
        }

        var unknown = stage.ComputeScalars.FirstOrDefault(given => !built.Inputs.Any(declared => string.Equals(declared.Name, given.InputName, StringComparison.Ordinal)));
        return unknown is null
            ? Result.Succeeded()
            : Failure.From(ComputeSetLog<BuiltCalculationResolution>.ScalarNotDeclared(logger, stageName, unknown.InputName, built.Name));
    }

    [ReturnsResultCodes(20633)]
    [ReturnsResultCodeRange(20620, 20621)]
    private static Result Tables(string stageName, PipelineTransformConfiguration stage, BuiltTransformationConfiguration built, ILogger<BuiltCalculationResolution> logger)
    {
        var missing = built.TableInputs.FirstOrDefault(declared => !stage.ComputeTables.Any(bound => string.Equals(bound.TableName, declared.Name, StringComparison.Ordinal)));
        if (missing is not null)
        {
            return Failure.From(ComputeSetLog<BuiltCalculationResolution>.TableNotBound(logger, stageName, missing.Name, built.Name));
        }

        var unknown = stage.ComputeTables.FirstOrDefault(bound => !built.TableInputs.Any(declared => string.Equals(declared.Name, bound.TableName, StringComparison.Ordinal)));
        return unknown is null ? Sources(stageName, stage, logger) : Failure.From(ComputeSetLog<BuiltCalculationResolution>.TableNotDeclared(logger, stageName, unknown.TableName, built.Name));
    }

    // A table's rows come from the stage, a named data set or a named output: the last two have to say which.
    [ReturnsResultCodes(20633)]
    private static Result Sources(string stageName, PipelineTransformConfiguration stage, ILogger<BuiltCalculationResolution> logger)
    {
        foreach (var bound in stage.ComputeTables)
        {
            var named = !string.IsNullOrWhiteSpace(bound.FromName);
            var reason = ComputeTableSources.ProblemOf(bound.FromKind, named);
            if (reason is not null)
            {
                return Failure.From(ComputeSetLog<BuiltCalculationResolution>.TableSourceInvalid(logger, stageName, bound.TableName, reason));
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20622, 20625)]
    private static Result Outputs(string stageName, PipelineTransformConfiguration stage, BuiltTransformationConfiguration built, ILogger<BuiltCalculationResolution> logger)
    {
        var missing = built.TableOutputs.FirstOrDefault(declared => !stage.ComputeOutputs.Any(routed => string.Equals(routed.OutputName, declared.Name, StringComparison.Ordinal)));
        if (missing is not null)
        {
            return Failure.From(ComputeSetLog<BuiltCalculationResolution>.OutputNotRouted(logger, stageName, missing.Name, built.Name));
        }

        var unknown = stage.ComputeOutputs.FirstOrDefault(routed => !built.TableOutputs.Any(declared => string.Equals(declared.Name, routed.OutputName, StringComparison.Ordinal)));
        if (unknown is not null)
        {
            return Failure.From(ComputeSetLog<BuiltCalculationResolution>.OutputNotDeclared(logger, stageName, unknown.OutputName, built.Name));
        }

        return Routes(stageName, stage, logger);
    }

    [ReturnsResultCodeRange(20624, 20625)]
    private static Result Routes(string stageName, PipelineTransformConfiguration stage, ILogger<BuiltCalculationResolution> logger)
    {
        foreach (var routed in stage.ComputeOutputs)
        {
            var named = !string.IsNullOrWhiteSpace(routed.RouteName);
            var reason = ComputeOutputRoutes.ProblemOf(routed.Route, named);
            if (reason is not null)
            {
                return Failure.From(ComputeSetLog<BuiltCalculationResolution>.RouteInvalid(logger, stageName, routed.OutputName, reason));
            }
        }

        var replacing = stage.ComputeOutputs.Count(routed => string.Equals(routed.Route, "Replace", StringComparison.Ordinal));
        return replacing <= 1 ? Result.Succeeded() : Failure.From(ComputeSetLog<BuiltCalculationResolution>.ManyReplaceRoutes(logger, stageName, replacing));
    }
}
