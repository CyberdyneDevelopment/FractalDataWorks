using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>comparison</c> parameter: how a row count is compared: exactly, at least or at most. Required.</summary>
[TypeOption(typeof(DataTestParameters), "comparison")]
public sealed class ComparisonDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="ComparisonDataTestParameter"/> class.</summary>
    public ComparisonDataTestParameter() : base("comparison", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.rowCountComparison;
}
