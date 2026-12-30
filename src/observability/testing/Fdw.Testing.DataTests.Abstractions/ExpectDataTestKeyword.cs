using System.Collections.Generic;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// <c>Expect</c>, an outcome keyword beside Then: a rule or a count. Its phrases: <c>"&lt;dataSet&gt;" to hold &lt;comparison&gt; &lt;count&gt;
/// rows</c> (or <c>row</c>); <c>"&lt;dataSet&gt;" to pass the rule "&lt;rule&gt;"</c>.
/// </summary>
[TypeOption(typeof(DataTestKeywords), "Expect")]
public sealed class ExpectDataTestKeyword : DataTestKeywordBase
{
    private IReadOnlyList<DataTestPhrase>? _phrases;

    /// <summary>Initializes a new instance of the <see cref="ExpectDataTestKeyword"/> class.</summary>
    public ExpectDataTestKeyword()
        : base("Expect", [new DataTestKeywordWord("en", "Expect")], []) { }

    /// <inheritdoc />
    public override IDataTestStepRole Role => DataTestStepRoles.Outcome;

    /// <inheritdoc />
    public override IReadOnlyList<DataTestPhrase> Phrases => _phrases ??=
    [
        ThenDataTestKeyword.RowCount("{dataSet} to hold {comparison} {count} rows"),
        ThenDataTestKeyword.RowCount("{dataSet} to hold {comparison} {count} row"),
        new DataTestPhrase("{dataSet} to pass the rule {rule}", [DataTestParameters.dataSet, DataTestParameters.rule],
            arguments => new DataTestQualityRuleStep(
                arguments.Value<string>(DataTestParameters.dataSet), arguments.Value<string>(DataTestParameters.rule))),
    ];
}
