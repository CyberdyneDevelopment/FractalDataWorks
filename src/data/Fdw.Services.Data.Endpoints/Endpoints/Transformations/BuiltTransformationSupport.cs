using System.Threading;
using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Transformations;
using Fdw.Data.Transformations.Configuration;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.Trees;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Endpoints.Logging;
using Fdw.Services.Etl.Transforms;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Turns the definition a request states for a Built transformation into the configuration that is stored, refusing it
/// first when an input is wrong, a formula cannot be built or checked, or a formula reads a field no input declares.
/// </summary>
/// <remarks>
/// The same engine checks a formula here as the one that compiles it when a pipeline runs, against the same limit settings,
/// so a definition that saves is one a run can compile.
/// </remarks>
internal static class BuiltTransformationSupport
{
    private const string NumberType = "Number";
    private const string FlagType = "Flag";
    private const string DateType = "Date";

    /// <summary>Checks and builds the configuration for a request.</summary>
    /// <param name="settings">Supplies the limits on a calculation.</param>
    /// <param name="name">The transformation's name.</param>
    /// <param name="description">The description, or null.</param>
    /// <param name="inputs">The declared inputs the request states.</param>
    /// <param name="results">The results the request states.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the reads of the limit settings.</param>
    /// <returns>The configuration ready to save, or the first refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<BuiltTransformationConfiguration>> Prepare(
        IEffectiveSettingsProvider settings,
        string name,
        string? description,
        IList<TransformationInputPayload> inputs,
        IList<BuiltResultPayload> results,
        ILogger<TransformationKindContext> logger,
        CancellationToken cancellationToken)
    {
        var limits = await CalculationLimitSettings.Read(settings, logger, cancellationToken).ConfigureAwait(false);
        if (!limits.HasSucceeded(out var limitsValue))
        {
            return limits.PassUp<BuiltTransformationConfiguration>();
        }

        var declared = Inputs(inputs, logger);
        if (!declared.HasSucceeded(out var declaredValue))
        {
            return declared.PassUp<BuiltTransformationConfiguration>();
        }

        var array = BuildArray(name, results, limitsValue!, logger);
        if (!array.HasSucceeded(out var arrayValue))
        {
            return array.PassUp<BuiltTransformationConfiguration>();
        }

        var undeclared = UndeclaredField(arrayValue!, declaredValue!, logger);
        if (!undeclared.IsSuccess)
        {
            return undeclared.PassUp<BuiltTransformationConfiguration>();
        }

        var built = BuiltTransformationConverter.ToConfiguration(name, arrayValue!, declaredValue!);
        built.Description = description;
        return Result<BuiltTransformationConfiguration>.Succeeded(built);
    }

    [ReturnsResultCodeRange(21550, 21552)]
    internal static Result<IReadOnlyList<BuiltTransformationInputConfiguration>> Inputs(
        IList<TransformationInputPayload> inputs, ILogger<TransformationKindContext> logger)
    {
        var declared = new List<BuiltTransformationInputConfiguration>(inputs.Count);
        foreach (var input in inputs)
        {
            var problem = InputProblem(input, declared, logger);
            if (problem is not null)
            {
                return Failure.From(problem);
            }

            declared.Add(new BuiltTransformationInputConfiguration { Name = input.Name, ValueType = input.ValueType, ExecutionOrder = declared.Count });
        }

        return Result<IReadOnlyList<BuiltTransformationInputConfiguration>>.Succeeded(declared);
    }

    [ReturnsResultCodeRange(21550, 21552)]
    private static IGenericMessage? InputProblem(
        TransformationInputPayload? input, List<BuiltTransformationInputConfiguration> declared, ILogger<TransformationKindContext> logger)
    {
        if (input is null || string.IsNullOrWhiteSpace(input.Name))
        {
            return BuiltTransformationEndpointLog<TransformationKindContext>.InputBlank(logger);
        }

        if (declared.Any(candidate => string.Equals(candidate.Name, input.Name, StringComparison.Ordinal)))
        {
            return BuiltTransformationEndpointLog<TransformationKindContext>.InputRepeated(logger, input.Name);
        }

        return string.Equals(input.ValueType, NumberType, StringComparison.Ordinal)
            || string.Equals(input.ValueType, FlagType, StringComparison.Ordinal)
            || string.Equals(input.ValueType, DateType, StringComparison.Ordinal)
            ? null
            : BuiltTransformationEndpointLog<TransformationKindContext>.InputTypeUnknown(logger, input.Name, input.ValueType);
    }

    // The engine's array for the request, mapped within the depth limit and then checked by the engine's own validator.
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<CalculationArrayDefinition> BuildArray(
        string name, IList<BuiltResultPayload> results, CalculationLimits limits, ILogger<TransformationKindContext> logger)
    {
        var definitions = new List<CalculationResultDefinition>(results.Count);
        foreach (var result in results)
        {
            var tree = BuiltFormulaMapper.ToNode(result.Name, result.Formula, limits.MaxDepth, logger);
            if (!tree.HasSucceeded(out var treeValue))
            {
                return tree.PassUp<CalculationArrayDefinition>();
            }

            definitions.Add(new CalculationResultDefinition(result.Name, treeValue!, result.IsKept));
        }

        var array = new CalculationArrayDefinition(name, definitions);
        // Why a date or date-time result is accepted here: a definition saves when the engine can run it. Every reader (a query filter,
        // a Compute stage) reads a result back through its value kind, so none of them refuses one.
        var checkedArray = CalculationArrayValidator.Validate(array, limits, logger, allowDateTimeResults: true);
        return !checkedArray.IsSuccess
            ? checkedArray.PassUp<CalculationArrayDefinition>()
            : Result<CalculationArrayDefinition>.Succeeded(array);
    }

    // A field a formula reads has to be an input, or a run would hand it nothing.
    [ReturnsResultCodes(21556)]
    private static Result UndeclaredField(
        CalculationArrayDefinition array, IReadOnlyList<BuiltTransformationInputConfiguration> declared, ILogger<TransformationKindContext> logger)
    {
        foreach (var result in array.Results)
        {
            var read = new List<string>();
            BuiltFormulaFields.Collect(result.Expression, read);
            var missing = read.FirstOrDefault(field => !declared.Any(input => string.Equals(input.Name, field, StringComparison.Ordinal)));
            if (missing is not null)
            {
                return Failure.From(BuiltTransformationEndpointLog<TransformationKindContext>.FieldNotDeclared(logger, result.Name, missing));
            }
        }

        return Result.Succeeded();
    }
}
