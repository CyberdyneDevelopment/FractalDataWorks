using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>dataSet</c> parameter: the data set a step reads or checks. Required.</summary>
[TypeOption(typeof(DataTestParameters), "dataSet")]
public sealed class DataSetDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="DataSetDataTestParameter"/> class.</summary>
    public DataSetDataTestParameter() : base("dataSet", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.dataSet;
}
