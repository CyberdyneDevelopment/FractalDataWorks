using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Operations.Configuration;

namespace Fdw.Services.Quality.Evaluations.QualityInRange;

/// <summary>The configuration of a InRange quality evaluation (FDW-9497), workflow.QualityInRangeEvaluationConfiguration: the severity, the field and the lowest and highest allowed values, as text read as numbers.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class QualityInRangeEvaluationConfiguration : IQualityEvaluationConfiguration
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

    /// <summary>Gets or sets the lowest allowed value, a number as text.</summary>
    public string? MinValue { get; set; }

    /// <summary>Gets or sets the highest allowed value, a number as text.</summary>
    public string? MaxValue { get; set; }
}
