using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Calculations.Results;
using Fdw.Results;

namespace Fdw.Calculations;

/// <summary>
/// Base class for calculation implementations.
/// Provides common functionality and enforces consistent patterns.
/// </summary>
/// <typeparam name="TInput">The input data type.</typeparam>
/// <typeparam name="TOutput">The output data type.</typeparam>
/// <ExcludeFromCodeCoverageReason>Base class with simple property assignments</ExcludeFromCodeCoverageReason>
[ExcludeFromCodeCoverage]
public abstract class CalculationBase<TInput, TOutput> : ICalculation<TInput, TOutput>
{
    private static readonly IReadOnlyList<string> EmptyList = Array.Empty<string>();

    /// <summary>
    /// Initializes a new instance of the <see cref="CalculationBase{TInput, TOutput}"/> class.
    /// </summary>
    /// <param name="calculationId">The unique calculation identifier.</param>
    /// <param name="name">The calculation name.</param>
    /// <param name="calculationType">The calculation type.</param>
    /// <param name="description">The calculation description.</param>
    protected CalculationBase(
        string calculationId,
        string name,
        string calculationType,
        string? description = null)
    {
        CalculationId = calculationId;
        Name = name;
        CalculationType = calculationType;
        Description = description;
    }

    /// <inheritdoc/>
    public string CalculationId { get; }

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public string? Description { get; }

    /// <inheritdoc/>
    public string CalculationType { get; }

    /// <inheritdoc/>
    /// <remarks>
    /// Override this property to declare datasets required by this calculation.
    /// Default implementation returns an empty list.
    /// </remarks>
    public virtual IReadOnlyList<string> RequiredDataSets => EmptyList;

    /// <inheritdoc/>
    /// <remarks>
    /// Override this property to declare other calculations this calculation depends on.
    /// Dependent calculations must execute first and store results in context.SharedState.
    /// Default implementation returns an empty list.
    /// </remarks>
    public virtual IReadOnlyList<string> DependsOn => EmptyList;

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<TOutput>> Execute(
        TInput input,
        ICalculationContext context,
        CancellationToken cancellationToken = default);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result> Validate(
        CancellationToken cancellationToken = default);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Result ValidateDependencies(ICalculationContext context)
    {
        var missingDataSets = RequiredDataSets
            .Where(ds => !context.SharedState.ContainsKey($"DataSet:{ds}"))
            .ToList();

        var missingCalculations = DependsOn
            .Where(calc => !context.SharedState.ContainsKey($"Calculation:{calc}"))
            .ToList();

        if (missingDataSets.Count == 0 && missingCalculations.Count == 0)
        {
            return Result.Succeeded();
        }

        var errors = new List<string>();

        if (missingDataSets.Count > 0)
        {
            errors.Add($"Missing required datasets: {string.Join(", ", missingDataSets)}");
        }

        if (missingCalculations.Count > 0)
        {
            errors.Add($"Missing dependent calculations: {string.Join(", ", missingCalculations)}");
        }

        return Failure.From(CalculationResultCodes.ByName("DependencyValidationFailed"), context.Logger, ResultDetails.Create().With("Errors", string.Join("; ", errors)));
    }
}
