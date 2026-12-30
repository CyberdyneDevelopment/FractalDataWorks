using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Transformations;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.Sets;
using Fdw.Services.Calculations.Abstractions.Trees;
using Fdw.Services.Calculations.Sets;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Etl.Transforms;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Turns the table inputs, derived values and table outputs a request states for a Built transformation into the configuration
/// that is stored, refusing it first when a name is wrong, a formula cannot be built, an output reads a name it cannot see, or
/// the engine refuses the set against the platform's limits.
/// </summary>
/// <remarks>
/// The same compiler checks a set here as the one that compiles it when a pipeline runs, against the same limit settings, so
/// a definition that saves is one a run can compile.
/// </remarks>
internal static class BuiltSetSupport
{
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<BuiltTransformationConfiguration>> Prepare(
        IEffectiveSettingsProvider settings,
        string name,
        string? description,
        IList<TransformationInputPayload> inputs,
        IList<TableInputPayload> tables,
        IList<DerivedValuePayload> derived,
        IList<TableOutputPayload> outputs,
        ILogger<TransformationKindContext> logger,
        CancellationToken cancellationToken)
    {
        var limits = await CalculationLimitSettings.Read(settings, logger, cancellationToken).ConfigureAwait(false);
        if (!limits.HasSucceeded(out var limitsValue))
        {
            return limits.PassUp<BuiltTransformationConfiguration>();
        }

        var setLimits = await CalculationLimitSettings.ReadSet(settings, logger, cancellationToken).ConfigureAwait(false);
        if (!setLimits.HasSucceeded(out var setLimitsValue))
        {
            return setLimits.PassUp<BuiltTransformationConfiguration>();
        }

        var scalars = BuiltTransformationSupport.Inputs(inputs, logger);
        if (!scalars.HasSucceeded(out var scalarsValue))
        {
            return scalars.PassUp<BuiltTransformationConfiguration>();
        }

        var definition = BuiltSetMapper.ToDefinition(name, tables, derived, outputs, limitsValue!.MaxDepth, logger);
        if (!definition.HasSucceeded(out var definitionValue))
        {
            return definition.PassUp<BuiltTransformationConfiguration>();
        }

        return Build(name, description, scalarsValue!, definitionValue!, limitsValue!, setLimitsValue!, logger);
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<BuiltTransformationConfiguration> Build(
        string name,
        string? description,
        IReadOnlyList<BuiltTransformationInputConfiguration> scalars,
        CalculationSetDefinition definition,
        CalculationLimits limits,
        SetLimits setLimits,
        ILogger<TransformationKindContext> logger)
    {
        var visible = BuiltSetVisibility.Check(definition, scalars.Select(scalar => scalar.Name), logger);
        if (!visible.IsSuccess)
        {
            return visible.PassUp<BuiltTransformationConfiguration>();
        }

        var compiled = new CalculationSetCompiler().Compile(definition, limits, setLimits);
        if (!compiled.HasSucceeded(out _))
        {
            return compiled.PassUp<BuiltTransformationConfiguration>();
        }

        var built = new BuiltTransformationConfiguration
        {
            Name = name,
            Description = description,
            Implementation = BuiltTransformationConfiguration.ImplementationName,
        };
        foreach (var scalar in scalars)
        {
            built.Inputs.Add(scalar);
        }

        var written = BuiltTransformationSetWriter.Apply(built, definition, logger);
        return !written.IsSuccess
            ? written.PassUp<BuiltTransformationConfiguration>()
            : Result<BuiltTransformationConfiguration>.Succeeded(built);
    }
}
