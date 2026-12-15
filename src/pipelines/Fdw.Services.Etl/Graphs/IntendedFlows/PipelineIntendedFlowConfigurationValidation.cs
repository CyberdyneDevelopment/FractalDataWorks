using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Etl.Graphs;

/// <summary>Registers the validator of an intended flow with the configuration validators (FDW-8724).</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "PipelineIntendedFlowConfiguration")]
public sealed class PipelineIntendedFlowConfigurationValidation : ValidatedConfiguration<PipelineIntendedFlowConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PipelineIntendedFlowConfigurationValidation"/> class.</summary>
    public PipelineIntendedFlowConfigurationValidation()
        : base("PipelineIntendedFlowConfiguration", new PipelineIntendedFlowConfigurationValidator())
    {
    }
}
