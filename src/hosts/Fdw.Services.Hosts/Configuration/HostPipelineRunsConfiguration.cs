using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Hosts.Configuration;

/// <summary>
/// The Host implementation of the PipelineRuns domain: the operational store a host keeps its runs in, and whether it takes up queued runs.
/// </summary>
/// <remarks>
/// Read from the server configuration tier, one row per host, named for the host. The settings are the PipelineRuns contract
/// (<see cref="IPipelineRunsImplementationConfiguration"/>) because the operations, quality, pipeline and run services read them without knowing this record.
/// </remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "PipelineRuns", ServiceType = "Host")]
public sealed partial class HostPipelineRunsConfiguration : IPipelineRunsImplementationConfiguration
{
    /// <summary>Gets or sets the identifier assigned by the store.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name this configuration is resolved by: the host's application name.</summary>
    /// <remarks>Mapped with no column of its own: the domain provider joins the domain row to this one, and the join carries the name in.</remarks>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the domain this implementation belongs to.</summary>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc/>
    /// <remarks>Set by the provider from the domain row; never persisted.</remarks>
    public string Implementation { get; set; } = string.Empty;

    /// <inheritdoc/>
    public string OperationalConnection { get; set; } = string.Empty;

    /// <inheritdoc/>
    /// <remarks>Null when the row leaves it unstated, which is refused; there is no default.</remarks>
    public bool? HostsRuns { get; set; }

    /// <inheritdoc/>
    /// <remarks>Null when the row leaves it unstated, which is refused; there is no default.</remarks>
    public bool? HostsQueuedRuns { get; set; }

    /// <summary>Gets or sets whether this is the current active version of the record.</summary>
    public bool IsCurrent { get; set; } = true;

    /// <summary>Gets or sets whether this record has been soft-deleted.</summary>
    public bool IsDeleted { get; set; }
}
