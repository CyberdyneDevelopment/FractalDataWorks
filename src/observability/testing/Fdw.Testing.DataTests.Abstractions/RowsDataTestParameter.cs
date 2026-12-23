using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>rows</c> parameter: the rows a scratch container is given, as the data table under the step. Required.</summary>
[TypeOption(typeof(DataTestParameters), "rows")]
public sealed class RowsDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="RowsDataTestParameter"/> class.</summary>
    public RowsDataTestParameter() : base("rows", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.rows;
}
