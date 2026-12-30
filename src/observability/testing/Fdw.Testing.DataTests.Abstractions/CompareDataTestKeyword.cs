using System.Collections.Generic;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// <c>Compare</c>, an action keyword beside When, the first that shows a keyword is only an option: <c>Compare the data set "&lt;dataSet&gt;" to the
/// data set "&lt;comparedDataSet&gt;"</c>.
/// </summary>
[TypeOption(typeof(DataTestKeywords), "Compare")]
public sealed class CompareDataTestKeyword : DataTestKeywordBase
{
    private IReadOnlyList<DataTestPhrase>? _phrases;

    /// <summary>Initializes a new instance of the <see cref="CompareDataTestKeyword"/> class.</summary>
    public CompareDataTestKeyword()
        : base("Compare", [new DataTestKeywordWord("en", "Compare")], []) { }

    /// <inheritdoc />
    public override IDataTestStepRole Role => DataTestStepRoles.Action;

    /// <inheritdoc />
    public override IReadOnlyList<DataTestPhrase> Phrases => _phrases ??=
    [
        new DataTestPhrase("the data set {dataSet} to the data set {comparedDataSet}",
            [DataTestParameters.dataSet, DataTestParameters.comparedDataSet],
            arguments => new DataTestCompareStep(
                arguments.Value<string>(DataTestParameters.dataSet), arguments.Value<string>(DataTestParameters.comparedDataSet))),
    ];
}
