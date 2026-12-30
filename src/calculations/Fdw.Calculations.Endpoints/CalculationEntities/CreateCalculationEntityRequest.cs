using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Fdw.Calculations.Endpoints.CalculationEntities;

/// <summary>
/// Request to create a new calculation entity.
/// </summary>
[ExcludeFromCodeCoverage]
public sealed class CreateCalculationEntityRequest
{
    /// <summary>Gets or sets the calculation entity name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional description.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets the calculation entity type name (e.g. "Windowed").</summary>
    public string CalculationEntityType { get; set; } = string.Empty;

    /// <summary>Gets or sets the declared inputs for this calculation.</summary>
    public IList<CalculationEntityInputDto> Inputs { get; set; } = [];

    /// <summary>Gets or sets the target DataSet name for output.</summary>
    public string? OutputDataSetName { get; set; }

    /// <summary>Gets or sets the result field name written to the output DataSet.</summary>
    public string? ResultFieldName { get; set; }

    /// <summary>Gets or sets the data type name for the result (e.g. "Decimal", "Int32").</summary>
    public string ResultDataTypeName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the calculation type's own settings, as a JSON object read into the configuration
    /// class <see cref="CalculationEntityType"/> declares — for Windowed, <c>TargetField</c> and
    /// <c>WindowFunction</c>. Required: the implementation is the record the
    /// calculation is written as.
    /// </summary>
    public JsonElement? Configuration { get; set; }

    /// <summary>Gets or sets whether the calculation runs. Required: the caller chooses, there is no default (FDW-3823).</summary>
    public bool? IsEnabled { get; set; }

    /// <summary>Gets or sets the workspace, by name, that owns the new calculation (FDW-9475): its Owns row is written there in the same unit as the calculation, and the default
    /// placement does not run. A workspace that is not there, is another tenant's, or that the caller may not add to refuses the create; it never falls back to the
    /// default workspace. <see langword="null"/> places it as before.</summary>
    public string? OwningWorkspace { get; set; }
}
