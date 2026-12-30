using Fdw.Configuration;

namespace Fdw.Services.Hosts.Abstractions;

/// <summary>
/// The PipelineRuns domain configuration: names which implementation is configured for a host's pipeline runs and holds its settings.
/// </summary>
/// <remarks>
/// One row per host, named for the host (its application name, as its Host row is), and read on the server tier: the store a host's runs are kept in and
/// whether it takes up queued runs are that host's own setup, and two hosts on one platform are set up differently (FDW-956).
/// </remarks>
public interface IPipelineRunsConfiguration
    : IDomainConfiguration
{
}
