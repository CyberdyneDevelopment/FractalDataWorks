using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>address</c> parameter: the container a step reads. Required.</summary>
[TypeOption(typeof(DataTestParameters), "address")]
public sealed class AddressDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="AddressDataTestParameter"/> class.</summary>
    public AddressDataTestParameter() : base("address", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.address;
}
