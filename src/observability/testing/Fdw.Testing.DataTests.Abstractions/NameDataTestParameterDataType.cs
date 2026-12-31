using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>name</c> data type: a name in double quotes, as a scratch container's, a column's or a parameter's.</summary>
[TypeOption(typeof(DataTestParameterDataTypes), "name")]
public sealed class NameDataTestParameterDataType : DataTestParameterDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="NameDataTestParameterDataType"/> class.</summary>
    public NameDataTestParameterDataType() : base("name") { }

    /// <inheritdoc />
    public override bool CanCapture(string candidate) => DataTestQuotedValue.CanCapture(candidate);

    /// <inheritdoc />
    [ReturnsResultCodeRange(21005, 21006)]
    public override Result<object> ReadText(string parameter, string text, ILogger logger)
        => DataTestQuotedValue.Read(parameter, text, mayBeEmpty: false, logger.ForOwner<NameDataTestParameterDataType>());
}
