using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>column</c> parameter: the column a step reads. Required.</summary>
[TypeOption(typeof(DataTestParameters), "column")]
public sealed class ColumnDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="ColumnDataTestParameter"/> class.</summary>
    public ColumnDataTestParameter() : base("column", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.name;
}
