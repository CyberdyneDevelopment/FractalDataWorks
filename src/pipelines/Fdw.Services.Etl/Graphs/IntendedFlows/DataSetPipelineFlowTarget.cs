using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Etl.Graphs;

/// <summary>The flow names a data set.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PipelineFlowTargets), "DataSet")]
public sealed class DataSetPipelineFlowTarget : PipelineFlowTargetBase
{
    /// <summary>Initializes a new instance of the <see cref="DataSetPipelineFlowTarget"/> class.</summary>
    public DataSetPipelineFlowTarget() : base("DataSet", namesDataSet: true, namesDataStore: false, namesPath: false, namesContainer: false)
    {
    }
}
