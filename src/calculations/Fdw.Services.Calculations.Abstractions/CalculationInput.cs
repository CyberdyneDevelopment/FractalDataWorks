namespace Fdw.Services.Calculations.Abstractions;

/// <summary>
/// Declares a named input to a calculation entity, specifying its kind and source.
/// </summary>
public sealed class CalculationInput
{
    /// <summary>Gets the kind of this input (DataSet).</summary>
    public ICalculationInputKind Kind { get; init; } = null!;

    /// <summary>Gets the DataSet name when <see cref="Kind"/> is DataSet; otherwise <see langword="null"/>.</summary>
    public string? DataSetName { get; init; }

    /// <summary>Gets the alias that identifies this input within the calculation.</summary>
    public string InputAlias { get; init; } = string.Empty;

    /// <summary>Creates a DataSet-sourced calculation input.</summary>
    public static CalculationInput FromDataSet(string dataSetName, string alias)
        => new() { Kind = CalculationInputKinds.ByName("DataSet"),
                   DataSetName = dataSetName, InputAlias = alias };
}
