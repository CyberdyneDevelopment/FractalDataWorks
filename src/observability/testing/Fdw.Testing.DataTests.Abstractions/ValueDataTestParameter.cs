using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>value</c> parameter: a value: a parameter's, or the one a column must equal. Required.</summary>
[TypeOption(typeof(DataTestParameters), "value")]
public sealed class ValueDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="ValueDataTestParameter"/> class.</summary>
    public ValueDataTestParameter() : base("value", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.text;
}
