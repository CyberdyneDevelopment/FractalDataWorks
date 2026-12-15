namespace Fdw.Services.Pipelines.Clients.Abstractions;

/// <summary>
/// What an abstract pipeline says it will read or write (FDW-8724), as the graph routes state it: a direction and a target, named by name.
/// </summary>
public class GraphIntendedFlowPayload
{
    /// <summary>Gets or sets the flow's Id; left out on a flow being stated, so the server gives it one.</summary>
    public System.Guid? Id { get; set; }

    /// <summary>Gets or sets whether the pipeline <c>Reads</c> or <c>Writes</c> the target.</summary>
    public string Direction { get; set; } = string.Empty;

    /// <summary>Gets or sets the kind of target: <c>DataSet</c>, <c>DataStore</c> or <c>Container</c>.</summary>
    public string TargetKind { get; set; } = string.Empty;

    /// <summary>Gets or sets the data set a <c>DataSet</c> target names.</summary>
    public string? DataSet { get; set; }

    /// <summary>Gets or sets the data store a <c>DataStore</c> or <c>Container</c> target names.</summary>
    public string? DataStore { get; set; }

    /// <summary>Gets or sets the path of the data store a <c>Container</c> target names.</summary>
    public string? Path { get; set; }

    /// <summary>Gets or sets the container a <c>Container</c> target names.</summary>
    public string? Container { get; set; }

    /// <summary>Gets or sets a note on why the pipeline is meant to read or write the target.</summary>
    public string? Note { get; set; }
}
