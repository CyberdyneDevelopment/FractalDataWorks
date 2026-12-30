using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Operations.Configuration;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>
/// The configuration of an ExecutionMonitor evaluation (FDW-9502), workflow.ExecutionMonitorEvaluationConfiguration: what every evaluation states, where its expected run
/// time comes from (an <see cref="ExpectationSources"/> option), the limits it states and the DateWindow evaluation whose window must hold a run. The source says which of
/// the members are stated; none is assumed.
/// </summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class ExecutionMonitorEvaluationConfiguration : IEvaluationImplementationConfiguration
{
    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted. It is the name of the evaluation type.</remarks>
    public string Implementation { get; set; } = string.Empty;

    /// <summary>Gets or sets the unique identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name, unique in a tenant.</summary>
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

    /// <summary>Gets or sets where the expected run time comes from, the name of an <see cref="ExpectationSources"/> option.</summary>
    public string ExpectationSource { get; set; } = string.Empty;

    /// <summary>Gets or sets how long a run or a fire may wait to start, in seconds; none when lateness is not judged.</summary>
    public int? StartWithinSeconds { get; set; }

    /// <summary>Gets or sets how long a run may run, in seconds, which a Stated source states.</summary>
    public int? RunWithinSeconds { get; set; }

    /// <summary>Gets or sets how many of the newest ended runs a History source reads.</summary>
    public int? HistoryRunCount { get; set; }

    /// <summary>Gets or sets how many standard deviations above the mean run time a History source expects a run to end by.</summary>
    public double? SigmaMultiplier { get; set; }

    /// <summary>Gets or sets how many ended runs a History source needs before it judges.</summary>
    public int? MinimumRuns { get; set; }

    /// <summary>Gets or sets the Id of the DateWindow evaluation whose window must hold a run; none when a missing run is not judged.</summary>
    public Guid? WindowEvaluationId { get; set; }
}
