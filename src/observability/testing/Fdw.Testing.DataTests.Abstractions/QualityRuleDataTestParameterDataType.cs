using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>qualityRule</c> data type: the name of a quality rule, in double quotes. Read as a name; the run resolves it.</summary>
[TypeOption(typeof(DataTestParameterDataTypes), "qualityRule")]
public sealed class QualityRuleDataTestParameterDataType : DataTestParameterDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="QualityRuleDataTestParameterDataType"/> class.</summary>
    public QualityRuleDataTestParameterDataType() : base("qualityRule") { }

    /// <inheritdoc />
    public override bool CanCapture(string candidate) => DataTestQuotedValue.CanCapture(candidate);

    /// <inheritdoc />
    [ReturnsResultCodeRange(21005, 21006)]
    public override Result<object> ReadText(string parameter, string text, ILogger logger)
        => DataTestQuotedValue.Read(parameter, text, mayBeEmpty: false, logger.ForOwner<QualityRuleDataTestParameterDataType>());
}
