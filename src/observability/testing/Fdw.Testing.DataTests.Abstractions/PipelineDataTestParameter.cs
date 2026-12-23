using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>pipeline</c> parameter: the pipeline a step runs or waits on. Required.</summary>
[TypeOption(typeof(DataTestParameters), "pipeline")]
public sealed class PipelineDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineDataTestParameter"/> class.</summary>
    public PipelineDataTestParameter() : base("pipeline", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.pipeline;
}
