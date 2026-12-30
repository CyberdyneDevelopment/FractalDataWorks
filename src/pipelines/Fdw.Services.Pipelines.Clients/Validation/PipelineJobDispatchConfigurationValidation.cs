using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Pipelines.Clients.Configuration;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Pipelines.Clients.Validation;

/// <summary>States that <see cref="PipelineJobDispatchConfiguration"/> is checked by <see cref="PipelineJobDispatchConfigurationValidator"/> when it is written.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "PipelineJobDispatchConfiguration")]
public sealed class PipelineJobDispatchConfigurationValidation : ValidatedConfiguration<PipelineJobDispatchConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PipelineJobDispatchConfigurationValidation"/> class.</summary>
    public PipelineJobDispatchConfigurationValidation()
        : base("PipelineJobDispatchConfiguration", new PipelineJobDispatchConfigurationValidator())
    {
    }
}
