using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>parameter</c> parameter: the name of a parameter a scenario sets. Required.</summary>
[TypeOption(typeof(DataTestParameters), "parameter")]
public sealed class ParameterNameDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="ParameterNameDataTestParameter"/> class.</summary>
    public ParameterNameDataTestParameter() : base("parameter", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.name;
}
