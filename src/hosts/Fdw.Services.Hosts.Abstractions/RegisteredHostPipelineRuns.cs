using System.Linq;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Hosts.Abstractions;

/// <summary>
/// Finds this host's pipeline runs among the registrations made so far, for a registration that decides which services to add before the container is built.
/// </summary>
/// <remarks>
/// The Host domain registers the value it read from the host's PipelineRuns row as the instance of <see cref="IHostPipelineRuns"/>. The Host domain
/// registers first, so a later domain's registration finds it here; a registration that finds none was run without the Host domain and refuses.
/// </remarks>
public static class RegisteredHostPipelineRuns
{
    /// <summary>Gets the pipeline runs the Host domain registered, or <see langword="null"/> when it has not registered them.</summary>
    /// <param name="services">The registrations made so far.</param>
    /// <returns>The host's pipeline runs, or <see langword="null"/>.</returns>
    public static IHostPipelineRuns? Of(IServiceCollection services)
        => services.LastOrDefault(descriptor => descriptor.ServiceType == typeof(IHostPipelineRuns))?.ImplementationInstance as IHostPipelineRuns;
}
