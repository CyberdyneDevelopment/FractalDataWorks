using System;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// The <c>rowCountComparison</c> data type: the words of one of <see cref="DataTestRowCountComparisons"/>, as "at least"; read as that
/// <see cref="IDataTestRowCountComparison"/>.
/// </summary>
[TypeOption(typeof(DataTestParameterDataTypes), "rowCountComparison")]
public sealed class RowCountComparisonDataTestParameterDataType : DataTestParameterDataTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="RowCountComparisonDataTestParameterDataType"/> class.</summary>
    public RowCountComparisonDataTestParameterDataType() : base("rowCountComparison") { }

    /// <inheritdoc />
    public override bool CanCapture(string candidate)
        => candidate.Length > 0 && !char.IsWhiteSpace(candidate[0]) && !char.IsWhiteSpace(candidate[candidate.Length - 1]) && candidate.IndexOf('"') < 0;

    /// <inheritdoc />
    [ReturnsResultCodes(21009)]
    public override Result<object> ReadText(string parameter, string text, ILogger logger)
    {
        var comparison = DataTestRowCountComparisons.All().FirstOrDefault(known => string.Equals(known.Words, text, StringComparison.OrdinalIgnoreCase));
        return comparison is not null
            ? Result<object>.Succeeded(comparison)
            : Failure.From(DataTestGrammarLog<RowCountComparisonDataTestParameterDataType>.NotAComparison(
                logger.ForOwner<RowCountComparisonDataTestParameterDataType>(), parameter, text, string.Join(", ", DataTestRowCountComparisons.All().Select(known => known.Words))));
    }
}
