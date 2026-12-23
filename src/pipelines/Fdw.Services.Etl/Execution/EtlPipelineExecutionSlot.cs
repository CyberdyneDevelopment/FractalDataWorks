using System.Diagnostics.CodeAnalysis;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;

namespace Fdw.Services.Etl.Execution;

/// <summary>Updates the host and slot of a run's metrics row (FDW-10331).</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[UpdateRecord]
public sealed class EtlPipelineExecutionSlot
{
    /// <summary>Gets or sets the host.</summary>
    public string ExecutingHost { get; set; } = string.Empty;

    /// <summary>Gets or sets the slot.</summary>
    public string ExecutingSlot { get; set; } = string.Empty;
}
