using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>referencedAddress</c> parameter: the container whose rows hold the values another container refers to. Required.</summary>
[TypeOption(typeof(DataTestParameters), "referencedAddress")]
public sealed class ReferencedAddressDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="ReferencedAddressDataTestParameter"/> class.</summary>
    public ReferencedAddressDataTestParameter() : base("referencedAddress", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.address;
}
