using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>filter</c> parameter: the filter rows are matched by. Required.</summary>
[TypeOption(typeof(DataTestParameters), "filter")]
public sealed class FilterDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="FilterDataTestParameter"/> class.</summary>
    public FilterDataTestParameter() : base("filter", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.filter;
}
