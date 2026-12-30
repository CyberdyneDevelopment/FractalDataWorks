using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>referencedFields</c> parameter: the fields of the referenced container, in the order of the fields that refer to them. Required.</summary>
[TypeOption(typeof(DataTestParameters), "referencedFields")]
public sealed class ReferencedFieldsDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="ReferencedFieldsDataTestParameter"/> class.</summary>
    public ReferencedFieldsDataTestParameter() : base("referencedFields", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.fields;
}
