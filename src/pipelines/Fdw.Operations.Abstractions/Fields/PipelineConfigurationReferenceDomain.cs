using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>A pipeline, by its Id.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationReferenceDomains), "Pipeline")]
public sealed class PipelineConfigurationReferenceDomain : ConfigurationReferenceDomainBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineConfigurationReferenceDomain"/> class.</summary>
    public PipelineConfigurationReferenceDomain()
        : base("Pipeline", "A pipeline, by its Id.", "/pipelines")
    {
    }
}
