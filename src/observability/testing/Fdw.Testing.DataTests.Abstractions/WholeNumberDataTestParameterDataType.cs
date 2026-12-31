using System.Globalization;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The <c>wholeNumber</c> data type: a whole number written as one word, as a row count; read as a <see cref="long"/>.</summary>
[TypeOption(typeof(DataTestParameterDataTypes), "wholeNumber")]
public sealed class WholeNumberDataTestParameterDataType : DataTestParameterDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="WholeNumberDataTestParameterDataType"/> class.</summary>
    public WholeNumberDataTestParameterDataType() : base("wholeNumber") { }

    /// <inheritdoc />
    public override bool CanCapture(string candidate) => candidate.Length > 0 && !candidate.Any(c => char.IsWhiteSpace(c) || c == '"');

    /// <inheritdoc />
    [ReturnsResultCodes(21007)]
    public override Result<object> ReadText(string parameter, string text, ILogger logger)
        => long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
            ? Result<object>.Succeeded(value)
            : Failure.From(DataTestGrammarLog<WholeNumberDataTestParameterDataType>.NotAWholeNumber(logger.ForOwner<WholeNumberDataTestParameterDataType>(), parameter, text));
}
