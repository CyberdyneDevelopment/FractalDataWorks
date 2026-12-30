using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.TreeResultCodes;
using Fdw.Services.Calculations.Abstractions.Trees;
using Fdw.Services.Calculations.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Calculations.Compilation;

/// <summary>
/// Compiles a calculation array, or a single chain, into one delegate built from expression trees.
/// </summary>
/// <remarks>
/// Why compile: a settlement run evaluates about a hundred results over tens of thousands of records, and walking an option
/// per node per record, boxing each value and building a dictionary of parameters at every step, costs more than the
/// arithmetic. The compiled delegate does the arithmetic and nothing else. Compile an array once per run and share the
/// result; compiling per record would cost more than it saves. The tree is validated first, so what reaches the compiler is
/// known to be well formed and a refusal is always a coded result.
/// </remarks>
public sealed class CalculationCompiler
{
    private readonly ILogger<CalculationCompiler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CalculationCompiler"/> class.
    /// </summary>
    /// <param name="logger">The logger; optional.</param>
    public CalculationCompiler(ILogger<CalculationCompiler>? logger = null)
    {
        _logger = logger ?? NullLogger<CalculationCompiler>.Instance;
    }

    /// <summary>Compiles one chain as an array with a single result named "result".</summary>
    /// <param name="chain">The tree.</param>
    /// <param name="limits">The stated limits.</param>
    /// <returns>The compiled calculation, or the coded refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<CompiledCalculation> Compile(CalculationNode chain, CalculationLimits limits) =>
        Compile(new CalculationArrayDefinition("chain", new[] { new CalculationResultDefinition("result", chain, true) }), limits);

    /// <summary>Compiles an array.</summary>
    /// <param name="array">The array.</param>
    /// <param name="limits">The stated limits.</param>
    /// <returns>The compiled calculation, or the coded refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<CompiledCalculation> Compile(CalculationArrayDefinition array, CalculationLimits limits) =>
        Compile(array, limits, allowDateTimeResults: false);

    /// <summary>Compiles an array, saying whether a result may be a date-time.</summary>
    /// <param name="array">The array.</param>
    /// <param name="limits">The stated limits.</param>
    /// <param name="allowDateTimeResults">
    /// True when the caller reads a date-time result back through <see cref="CompiledCalculation.EmittedKinds"/>; false for a caller
    /// that reads every result as a number, which is then refused a tree whose result is a date-time.
    /// </param>
    /// <returns>The compiled calculation, or the coded refusal.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<CompiledCalculation> Compile(CalculationArrayDefinition array, CalculationLimits limits, bool allowDateTimeResults)
    {
        CalculationCompilerLog<CalculationCompiler>.CompileStarted(_logger, array.Name, array.Results.Count);
        var validation = CalculationArrayValidator.Validate(array, limits, _logger, allowDateTimeResults);
        if (!validation.IsSuccess)
        {
            CalculationCompilerLog<CalculationCompiler>.CompileRefused(_logger, array.Name, validation.Code?.Name);
            return validation.PassUp<CompiledCalculation>();
        }

        try
        {
            return Result<CompiledCalculation>.Succeeded(Build(array));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return Failure.From(CalculationTreeResultCodes.ByName("OperandTypeMismatch"),
                _logger, ResultDetails.Create("node", array.Name, "reason", exception.Message));
        }
    }

    private CompiledCalculation Build(CalculationArrayDefinition array)
    {
        var unit = new CalculationCompileUnit();
        var statements = new List<Expression>(array.Results.Count);
        var names = new List<string>(array.Results.Count);
        var emitted = new List<string>(array.Results.Count);
        foreach (var result in array.Results)
        {
            statements.Add(unit.Statement(result, names.Count, result.Emit ? emitted.Count : -1));
            names.Add(result.Name);
            if (result.Emit)
            {
                emitted.Add(result.Name);
            }
        }

        var compiled = new CompiledCalculation(unit.Compile(statements), emitted, unit.EmittedKinds, names, unit.Labels, _logger);
        CalculationCompilerLog<CalculationCompiler>.CompileCompleted(_logger, array.Name, names.Count, emitted.Count, unit.Labels.Count);
        return compiled;
    }
}
