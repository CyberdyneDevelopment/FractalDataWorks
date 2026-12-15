using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Operations.Configuration;

namespace Fdw.Services.Quality.Evaluations.QualityDistinctCountInRange;

/// <summary>The configuration of a DistinctCountInRange quality evaluation (FDW-9497), workflow.QualityDistinctCountInRangeEvaluationConfiguration: the severity, the field and the lowest and highest number of distinct values.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class QualityDistinctCountInRangeEvaluationConfiguration : IQualityEvaluationConfiguration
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

    /// <summary>Gets or sets the fewest distinct values allowed.</summary>
    public long? MinCount { get; set; }

    /// <summary>Gets or sets the most distinct values allowed.</summary>
    public long? MaxCount { get; set; }
}
