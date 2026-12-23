using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>count</c> parameter: a row count. Required.</summary>
[TypeOption(typeof(DataTestParameters), "count")]
public sealed class CountDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="CountDataTestParameter"/> class.</summary>
    public CountDataTestParameter() : base("count", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.wholeNumber;
}
