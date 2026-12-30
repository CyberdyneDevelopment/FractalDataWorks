using System;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>Removes one intended flow of an abstract pipeline (FDW-8724): both from the route.</summary>
public class RemovePipelineIntendedFlowRequest
{
    /// <summary>Gets or sets the abstract pipeline.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the flow's Id.</summary>
    public Guid FlowId { get; set; }
}
