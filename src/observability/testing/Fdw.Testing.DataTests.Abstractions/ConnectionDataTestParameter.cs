using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>connection</c> parameter: a configured connection a step reads through. Required.</summary>
[TypeOption(typeof(DataTestParameters), "connection")]
public sealed class ConnectionDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="ConnectionDataTestParameter"/> class.</summary>
    public ConnectionDataTestParameter() : base("connection", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.connection;
}
