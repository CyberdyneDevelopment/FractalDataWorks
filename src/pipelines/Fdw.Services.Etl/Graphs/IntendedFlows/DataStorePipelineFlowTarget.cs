using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Graphs;

/// <summary>The flow names a data store.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PipelineFlowTargets), "DataStore")]
public sealed class DataStorePipelineFlowTarget : PipelineFlowTargetBase
{
    /// <summary>Initializes a new instance of the <see cref="DataStorePipelineFlowTarget"/> class.</summary>
    public DataStorePipelineFlowTarget() : base("DataStore", namesDataSet: false, namesDataStore: true, namesPath: false, namesContainer: false)
    {
    }
}
