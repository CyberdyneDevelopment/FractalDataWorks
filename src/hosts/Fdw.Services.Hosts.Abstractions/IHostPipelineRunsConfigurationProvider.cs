using Fdw.Services.Abstractions;

namespace Fdw.Services.Hosts.Abstractions;

/// <summary>Supplies the Host implementation of the PipelineRuns domain's own configuration.</summary>
public interface IHostPipelineRunsConfigurationProvider
    : IImplementationConfigurationProvider<IPipelineRunsImplementationConfiguration>
{
}
