using System.Diagnostics.CodeAnalysis;

namespace Fdw.Calculations.Endpoints.CalculationEntities;

/// <summary>
/// DTO representing a single input declaration for a calculation entity.
/// </summary>
[ExcludeFromCodeCoverage]
public sealed class CalculationEntityInputDto
{
    /// <summary>Gets or sets the alias identifying this input within the calculation.</summary>
    public string InputAlias { get; set; } = string.Empty;

    /// <summary>Gets or sets the input kind: "DataSet".</summary>
    public string InputKind { get; set; } = string.Empty;

    /// <summary>Gets or sets the DataSet name (when InputKind is "DataSet").</summary>
    public string? DataSetName { get; set; }
}
