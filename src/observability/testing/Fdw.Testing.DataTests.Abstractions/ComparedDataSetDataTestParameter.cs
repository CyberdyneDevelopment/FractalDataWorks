using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>comparedDataSet</c> parameter: the data set another is compared with. Required.</summary>
[TypeOption(typeof(DataTestParameters), "comparedDataSet")]
public sealed class ComparedDataSetDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="ComparedDataSetDataTestParameter"/> class.</summary>
    public ComparedDataSetDataTestParameter() : base("comparedDataSet", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.dataSet;
}
