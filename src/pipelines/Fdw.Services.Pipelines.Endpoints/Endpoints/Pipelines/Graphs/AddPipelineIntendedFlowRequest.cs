using Fdw.Services.Pipelines.Clients.Abstractions;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>States one more intended flow of an abstract pipeline (FDW-8724): the pipeline from the route, the flow from the body.</summary>
public class AddPipelineIntendedFlowRequest : GraphIntendedFlowPayload
{
    /// <summary>Gets or sets the abstract pipeline, from the route.</summary>
    public string Name { get; set; } = string.Empty;
}
