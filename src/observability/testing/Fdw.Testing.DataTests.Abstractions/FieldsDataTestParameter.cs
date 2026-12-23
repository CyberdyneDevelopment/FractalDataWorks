using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>fields</c> parameter: the fields a step reads together. Required.</summary>
[TypeOption(typeof(DataTestParameters), "fields")]
public sealed class FieldsDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="FieldsDataTestParameter"/> class.</summary>
    public FieldsDataTestParameter() : base("fields", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.fields;
}
