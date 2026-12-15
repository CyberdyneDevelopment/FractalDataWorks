using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Operations.Configuration;

namespace Fdw.Services.Quality.Evaluations.QualityNullPercentageBelow;

/// <summary>The configuration of a NullPercentageBelow quality evaluation (FDW-9497), workflow.QualityNullPercentageBelowEvaluationConfiguration: the severity, the field and the highest allowed share of null values, 0 to 100.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class QualityNullPercentageBelowEvaluationConfiguration : IQualityEvaluationConfiguration
{
    /// <inheritdoc/>
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string Implementation { get; set; } = string.Empty;

    /// <inheritdoc/>
    public Guid Id { get; set; }

    /// <inheritdoc/>
    public string Name { get; set; } = string.Empty;

    /// <inheritdoc/>
    // Why [NotStored]: the description is kept in the descriptions table in the language of the caller's tenant, which the implementation table cannot hold; the provider
    // fills the member for every set it reads. Off the mapper, it is no column of the table.
    [NotStored]
    public string? Description { get; set; }

    /// <inheritdoc/>
    public bool IsEnabled { get; set; }

    /// <inheritdoc/>
    public bool FiresOnEntry { get; set; }

    /// <inheritdoc/>
    [ConfigurationChildCascade(typeof(AuthoritativeChildCascade))]
    public IList<EvaluationRuleConfiguration> Rules { get; set; } = [];

    /// <inheritdoc/>
    public string Severity { get; set; } = string.Empty;

    /// <summary>Gets or sets the field the check reads.</summary>
    public string FieldName { get; set; } = string.Empty;

    /// <summary>Gets or sets the highest allowed share of rows whose field is null, 0 to 100.</summary>
    public double MaxPercentage { get; set; }
}
