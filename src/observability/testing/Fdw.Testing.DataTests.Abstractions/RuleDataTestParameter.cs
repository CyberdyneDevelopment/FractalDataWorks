using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>rule</c> parameter: the quality rule a data set must pass. Required.</summary>
[TypeOption(typeof(DataTestParameters), "rule")]
public sealed class RuleDataTestParameter : DataTestParameterBase
{
    /// <summary>Initializes a new instance of the <see cref="RuleDataTestParameter"/> class.</summary>
    public RuleDataTestParameter() : base("rule", required: true) { }

    /// <inheritdoc />
    public override IDataTestParameterDataType DataType => DataTestParameterDataTypes.qualityRule;
}
