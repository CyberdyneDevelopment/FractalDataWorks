using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Operations.Configuration;

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>
/// The configuration of an HCL-LCL evaluation (FDW-9501), workflow.HclLclEvaluationConfiguration: what every evaluation states, the fact it measures and where its control
/// limits come from (a <see cref="ControlLimitSources"/> option). The source says which of the limit members are stated; none is assumed.
/// </summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class HclLclEvaluationConfiguration : IEvaluationImplementationConfiguration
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

    /// <summary>Gets or sets the fact measured: the name of a fact a judged subject reports as a number, such as <c>latency</c> or <c>rowsOut</c>.</summary>
    public string MeasuredFact { get; set; } = string.Empty;

    /// <summary>Gets or sets where the control limits come from, the name of a <see cref="ControlLimitSources"/> option.</summary>
    public string LimitSource { get; set; } = string.Empty;

    /// <summary>Gets or sets the high control limit a Stated source states.</summary>
    public double? HighLimit { get; set; }

    /// <summary>Gets or sets the low control limit a Stated source states.</summary>
    public double? LowLimit { get; set; }

    /// <summary>Gets or sets how many standard deviations from the mean a Computed source puts its limits.</summary>
    public double? SigmaMultiplier { get; set; }

    /// <summary>Gets or sets how many of the newest samples a Computed source reads.</summary>
    public int? SampleCount { get; set; }

    /// <summary>Gets or sets how many samples a Computed source needs before it judges.</summary>
    public int? MinimumSamples { get; set; }
}
