using System.Collections.Generic;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// <c>When</c>, the action keyword: what a scenario does. Its phrases: <c>the data set "&lt;dataSet&gt;" is read</c>; <c>the pipeline
/// "&lt;pipeline&gt;" has run</c>.
/// </summary>
[TypeOption(typeof(DataTestKeywords), "When")]
public sealed class WhenDataTestKeyword : DataTestKeywordBase
{
    private IReadOnlyList<DataTestPhrase>? _phrases;

    /// <summary>Initializes a new instance of the <see cref="WhenDataTestKeyword"/> class.</summary>
    public WhenDataTestKeyword()
        : base("When", [new DataTestKeywordWord("en", "When")], []) { }

    /// <inheritdoc />
    public override IDataTestStepRole Role => DataTestStepRoles.Action;

    /// <inheritdoc />
    public override IReadOnlyList<DataTestPhrase> Phrases => _phrases ??=
    [
        new DataTestPhrase("the data set {dataSet} is read", [DataTestParameters.dataSet],
            arguments => new DataTestDataSetReadStep(arguments.Value<string>(DataTestParameters.dataSet))),
        new DataTestPhrase("the pipeline {pipeline} has run", [DataTestParameters.pipeline],
            arguments => new DataTestPipelineRunStep(arguments.Value<string>(DataTestParameters.pipeline))),
    ];
}
