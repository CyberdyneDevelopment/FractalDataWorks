using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Transformations;
using Fdw.Data.Transformations.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Calculations.Abstractions.Runtime;
using Fdw.Services.Calculations.Compilation;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Transforms;

/// <summary>
/// Evaluates a Built transformation for a query filter: the calculation a filter names for its value, run with the values the filter
/// supplies for its inputs, in process.
/// </summary>
/// <remarks>
/// The calculation is compiled by the same engine and against the same limit settings as a Compute stage, and may yield a number, a date or a date-time.
/// The current time comes from the <see cref="TimeProvider"/> the host registered, once per
/// evaluation. Every input the calculation declares needs a value and every value needs a declared input; a missing one fails the
/// evaluation naming the calculation and the input, and nothing is assumed.
/// </remarks>
public sealed class BuiltFilterCalculations : IFilterCalculations
{
    // The value type an input declares, and the CLR type a filter's value for it must have.
    private static readonly Dictionary<string, Type> InputTypes = new(StringComparer.Ordinal)
    {
        ["Number"] = typeof(decimal),
        ["Flag"] = typeof(bool),
        ["Date"] = typeof(DateOnly),
    };

    private readonly ITransformationConfigurationProvider _transformations;
    private readonly IEffectiveSettingsProvider _settings;
    private readonly TimeProvider _clock;
    private readonly ILogger<BuiltFilterCalculations> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="BuiltFilterCalculations"/> class.
    /// </summary>
    /// <param name="transformations">Finds the calculation by name.</param>
    /// <param name="settings">Supplies the limits on a calculation.</param>
    /// <param name="clock">The source of the current time.</param>
    /// <param name="logger">The logger refusals are written to.</param>
    public BuiltFilterCalculations(
        ITransformationConfigurationProvider transformations,
        IEffectiveSettingsProvider settings,
        TimeProvider clock,
        ILogger<BuiltFilterCalculations>? logger = null)
    {
        _transformations = transformations;
        _settings = settings;
        _clock = clock;
        _logger = logger ?? NullLogger<BuiltFilterCalculations>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<FilterCalculationValue>> Evaluate(
        string calculation, IReadOnlyDictionary<string, object?> inputs, CancellationToken cancellationToken = default)
    {
        var built = await Find(calculation, cancellationToken).ConfigureAwait(false);
        if (!built.HasSucceeded(out var builtValue))
        {
            return built.PassUp<FilterCalculationValue>();
        }

        var record = Record(calculation, builtValue!, inputs);
        if (!record.HasSucceeded(out var recordValue))
        {
            return record.PassUp<FilterCalculationValue>();
        }

        var compiled = await Compile(calculation, builtValue!, cancellationToken).ConfigureAwait(false);
        if (!compiled.HasSucceeded(out var compiledValue))
        {
            return compiled.PassUp<FilterCalculationValue>();
        }

        var state = new CalculationRunState { Clock = _clock.GetUtcNow };
        var results = new decimal[compiledValue!.EmittedNames.Count];
        if (!compiledValue!.TryEvaluate(recordValue!, results, state))
        {
            FilterCalculationLog<BuiltFilterCalculations>.CalculationFailed(_logger, calculation);
            return compiledValue!.Describe(state).PassUp<FilterCalculationValue>();
        }

        FilterCalculationLog<BuiltFilterCalculations>.Evaluated(_logger, calculation, inputs.Count);
        var kind = compiledValue!.EmittedKinds[0];
        return Result<FilterCalculationValue>.Succeeded(new FilterCalculationValue(kind.ClrType, kind.Read(results[0])));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<BuiltTransformationConfiguration>> Find(string calculation, CancellationToken cancellationToken)
    {
        // A failed read is passed up with its own code; only a calculation that is not there answers CalculationNotFound (FDW-8952).
        // Record-only: a built calculation reads the transformation's fields, not its description; it needs no DescriptionLanguage (FDW-10803). The level and caller are unchanged.
        var read = (await _transformations.Get(calculation, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(FilterCalculationLog<BuiltFilterCalculations>.CalculationNotFound(_logger, calculation)));
        if (!read.HasSucceeded(out var readValue))
        {
            return read.PassUp<BuiltTransformationConfiguration>();
        }

        if (readValue is not BuiltTransformationConfiguration built)
        {
            return Failure.From(
                FilterCalculationLog<BuiltFilterCalculations>.NotASingleValue(_logger, calculation, readValue!.Implementation, "records"));
        }

        return built.TableOutputs.Count > 0
            ? Failure.From(FilterCalculationLog<BuiltFilterCalculations>.NotASingleValue(_logger, calculation, built.Implementation, "tables"))
            : Result<BuiltTransformationConfiguration>.Succeeded(built);
    }

    // The record the calculation reads: one value per declared input, each of the type the input declares.
    [ReturnsResultCodes(21000)]
    [ReturnsResultCodeRange(20000, 20001)]
    private Result<IReadOnlyDictionary<string, object?>> Record(
        string calculation, BuiltTransformationConfiguration built, IReadOnlyDictionary<string, object?> inputs)
    {
        foreach (var supplied in inputs.Keys)
        {
            if (!built.Inputs.Any(declared => string.Equals(declared.Name, supplied, StringComparison.Ordinal)))
            {
                return Failure.From(FilterCalculationLog<BuiltFilterCalculations>.InputNotDeclared(_logger, calculation, supplied));
            }
        }

        var record = new Dictionary<string, object?>(built.Inputs.Count, StringComparer.Ordinal);
        foreach (var declared in built.Inputs)
        {
            if (!inputs.TryGetValue(declared.Name, out var value) || value is null)
            {
                return Failure.From(FilterCalculationLog<BuiltFilterCalculations>.InputNotSupplied(_logger, calculation, declared.Name));
            }

            if (!InputTypes.TryGetValue(declared.ValueType, out var expected) || value.GetType() != expected)
            {
                return Failure.From(
                    FilterCalculationLog<BuiltFilterCalculations>.InputWrongType(_logger, calculation, declared.Name, declared.ValueType, value.GetType().Name));
            }

            record[declared.Name] = value;
        }

        return Result<IReadOnlyDictionary<string, object?>>.Succeeded(record);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<CompiledCalculation>> Compile(string calculation, BuiltTransformationConfiguration built, CancellationToken cancellationToken)
    {
        var limits = await CalculationLimitSettings.Read(_settings, _logger, cancellationToken).ConfigureAwait(false);
        if (!limits.HasSucceeded(out var limitsValue))
        {
            return limits.PassUp<CompiledCalculation>();
        }

        var array = BuiltTransformationConverter.ToArray(built, limitsValue!, _logger);
        if (!array.HasSucceeded(out var arrayValue))
        {
            return array.PassUp<CompiledCalculation>();
        }

        var kept = arrayValue!.Results.Count(result => result.Emit);
        if (kept != 1)
        {
            return Failure.From(FilterCalculationLog<BuiltFilterCalculations>.NotOneKeptResult(_logger, calculation, kept));
        }

        var compiled = new CalculationCompiler().Compile(arrayValue!, limitsValue!, allowDateTimeResults: true);
        if (!compiled.IsSuccess)
        {
            FilterCalculationLog<BuiltFilterCalculations>.CalculationRefused(_logger, calculation);
        }

        return compiled;
    }
}
