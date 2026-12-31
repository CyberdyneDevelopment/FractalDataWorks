namespace Fdw.Web.Calculations.Clients.CalculationEntities;

/// <summary>
/// Represents a single input declaration for a calculation entity.
/// </summary>
public sealed class CalculationEntityInputModel
{
    /// <summary>
    /// Gets or sets the alias identifying this input within the calculation.
    /// </summary>
    public string InputAlias { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the input kind: "DataSet".
    /// </summary>
    public string InputKind { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the DataSet name when <see cref="InputKind"/> is "DataSet".
    /// </summary>
    public string? DataSetName { get; set; }
}
