using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Etl.Graphs;

/// <summary>
/// What an abstract pipeline says it will read or write (FDW-8724): a direction and a target, named by name before any step is built.
/// </summary>
/// <remarks>
/// Cascade child of the graph, in <c>pipe.PipelineIntendedFlow</c>. A target is a data set, a data store or a container of a data store, and it is named with
/// no foreign key: it may be external and not registered, or abstract itself. A flow never makes a pipeline runnable; the save that gives the pipeline
/// components carries none, so they are replaced.
/// </remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Pipeline")]
public sealed partial class PipelineIntendedFlowConfiguration : IGenericConfiguration
{
    /// <summary>Gets or sets the flow's Id.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Gets or sets the name of the <see cref="PipelineFlowDirections"/> option: whether the pipeline reads the target or writes it.</summary>
    public string Direction { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the <see cref="PipelineFlowTargets"/> option: what kind of thing the target is.</summary>
    public string TargetKind { get; set; } = string.Empty;

    /// <summary>Gets or sets the data set a DataSet target names.</summary>
    public string? DataSetName { get; set; }

    /// <summary>Gets or sets the data store a DataStore or Container target names.</summary>
    public string? DataStoreName { get; set; }

    /// <summary>Gets or sets the path of the data store a Container target names.</summary>
    public string? PathName { get; set; }

    /// <summary>Gets or sets the container a Container target names.</summary>
    public string? ContainerName { get; set; }

    /// <summary>Gets or sets a note on why the pipeline is meant to read or write the target.</summary>
    public string? Note { get; set; }

    /// <summary>Gets or sets the flow's position among the pipeline's flows.</summary>
    public int Ordinal { get; set; }
}
