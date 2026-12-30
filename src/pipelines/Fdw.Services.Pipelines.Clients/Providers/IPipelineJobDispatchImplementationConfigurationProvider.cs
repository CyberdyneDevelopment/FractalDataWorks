using Fdw.Services.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;

namespace Fdw.Services.Pipelines.Clients.Providers;

/// <summary>Supplies the PipelineJobDispatch implementation rows to the domain that registers it.</summary>
public interface IPipelineJobDispatchImplementationConfigurationProvider
    : IImplementationConfigurationProvider<IPipelineJobDispatchImplementationConfiguration>
{
}
