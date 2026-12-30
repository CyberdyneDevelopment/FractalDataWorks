using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>container</c> parameter: the name of a scratch container: rows a test supplies, kept apart from every real data set. Required.</summary>
[TypeOption(typeof(DataTestParameters), "container")]
public sealed class ContainerDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="ContainerDataTestParameter"/> class.</summary>
    public ContainerDataTestParameter() : base("container", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.name;
}
