using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Validation.Configuration;

namespace Fdw.Services.Hosts.Validation;

/// <summary>
/// States that <see cref="IPipelineRunsImplementationConfiguration"/> (and what implements it, so the Host implementation's row) is checked by
/// <see cref="HostPipelineRunsConfigurationValidator"/> when it is written.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationValidators), "IPipelineRunsImplementationConfiguration")]
public sealed class HostPipelineRunsConfigurationValidation : ValidatedConfiguration<IPipelineRunsImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="HostPipelineRunsConfigurationValidation"/> class.</summary>
    public HostPipelineRunsConfigurationValidation()
        : base("IPipelineRunsImplementationConfiguration", new HostPipelineRunsConfigurationValidator())
    {
    }
}
