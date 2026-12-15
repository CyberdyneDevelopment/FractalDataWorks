using Fdw.Configuration;

namespace Fdw.Services.Pipelines.Clients.Abstractions;

/// <summary>
/// Where this host sends a pipeline job request whose caller names no connection: one current row of the
/// <c>PipelineJobDispatch</c> domain on the host's server tier.
/// </summary>
/// <remarks>
/// Why the server tier: which host runs a pipeline for this host is how this host is set up, and two hosts on one platform
/// send to different places, so the row is the host's own, read through <c>ServerConnection</c> as the hosting rows are.
/// </remarks>
public interface IPipelineJobDispatchImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets the name of the platform's HTTP connection this host's pipeline job requests go to when the caller names none.</summary>
    string DefaultConnectionName { get; }
}
