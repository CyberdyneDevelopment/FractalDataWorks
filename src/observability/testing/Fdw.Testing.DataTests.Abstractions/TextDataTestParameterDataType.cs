using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>text</c> data type: text in double quotes, as a parameter's value or a column's value; it may be empty.</summary>
[TypeOption(typeof(DataTestParameterDataTypes), "text")]
public sealed class TextDataTestParameterDataType : DataTestParameterDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="TextDataTestParameterDataType"/> class.</summary>
    public TextDataTestParameterDataType() : base("text") { }

    /// <inheritdoc />
    public override bool CanCapture(string candidate) => DataTestQuotedValue.CanCapture(candidate);

    /// <inheritdoc />
    [ReturnsResultCodeRange(21005, 21006)]
    public override Result<object> ReadText(string parameter, string text, ILogger logger)
        => DataTestQuotedValue.Read(parameter, text, mayBeEmpty: true, logger.ForOwner<TextDataTestParameterDataType>());
}
