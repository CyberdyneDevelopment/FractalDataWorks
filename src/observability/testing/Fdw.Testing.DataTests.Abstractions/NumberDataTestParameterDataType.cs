using System.Globalization;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// The <c>number</c> data type: a number written as one word with a point for its decimals, as <c>0.2</c>; read as a <see cref="decimal"/>. A
/// formula's numeric input is of this type.
/// </summary>
[TypeOption(typeof(DataTestParameterDataTypes), "number")]
public sealed class NumberDataTestParameterDataType : DataTestParameterDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="NumberDataTestParameterDataType"/> class.</summary>
    public NumberDataTestParameterDataType() : base("number") { }

    /// <inheritdoc />
    public override bool CanCapture(string candidate) => candidate.Length > 0 && !candidate.Any(c => char.IsWhiteSpace(c) || c == '"');

    /// <inheritdoc />
    [ReturnsResultCodes(21008)]
    public override Result<object> ReadText(string parameter, string text, ILogger logger)
        => decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? Result<object>.Succeeded(value)
            : Failure.From(DataTestGrammarLog<NumberDataTestParameterDataType>.NotANumber(logger.ForOwner<NumberDataTestParameterDataType>(), parameter, text));
}
