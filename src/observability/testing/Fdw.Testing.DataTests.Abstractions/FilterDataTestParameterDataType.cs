using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// The <c>filter</c> data type: the rest of the step line as written, as <c>Price &lt; 0</c>. It is read as text; the run turns it into a filter of
/// the data set it reads, so this type states no filter grammar.
/// </summary>
[TypeOption(typeof(DataTestParameterDataTypes), "filter")]
public sealed class FilterDataTestParameterDataType : DataTestParameterDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="FilterDataTestParameterDataType"/> class.</summary>
    public FilterDataTestParameterDataType() : base("filter") { }

    /// <inheritdoc />
    public override bool CanCapture(string candidate)
        => candidate.Trim().Length > 0 && !char.IsWhiteSpace(candidate[0]) && !char.IsWhiteSpace(candidate[candidate.Length - 1]);

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Result<object> ReadText(string parameter, string text, ILogger logger) => Result<object>.Succeeded(text);
}
