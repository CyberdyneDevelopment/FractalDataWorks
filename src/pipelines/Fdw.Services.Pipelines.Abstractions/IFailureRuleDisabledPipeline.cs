using System;

namespace Fdw.Services.Pipelines.Abstractions;

/// <summary>What a failure rule writes on a pipeline it switches off (FDW-3864).</summary>
public interface IFailureRuleDisabledPipeline
{
    /// <summary>Gets the pipeline's durable id.</summary>
    Guid Id { get; }

    /// <summary>Gets or sets whether the pipeline runs.</summary>
    bool IsEnabled { get; set; }

    /// <summary>Gets or sets when a failure rule switched it off.</summary>
    DateTimeOffset? DisabledByFailureRuleAt { get; set; }

    /// <summary>Gets or sets the run whose end passed the rule.</summary>
    Guid? DisabledByFailureRuleRunId { get; set; }
}
