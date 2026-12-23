using System.Collections.Generic;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// <c>Given</c>, the context keyword: what a scenario reads. Its phrases: <c>the data set "&lt;dataSet&gt;"</c>; <c>a scratch container
/// "&lt;container&gt;" with these rows</c> and a data table; <c>a parameter "&lt;parameter&gt;" is "&lt;value&gt;"</c>; <c>the connection
/// "&lt;connection&gt;"</c>.
/// </summary>
[TypeOption(typeof(DataTestKeywords), "Given")]
public sealed class GivenDataTestKeyword : DataTestKeywordBase
{
    private IReadOnlyList<DataTestPhrase>? _phrases;

    /// <summary>Initializes a new instance of the <see cref="GivenDataTestKeyword"/> class.</summary>
    public GivenDataTestKeyword()
        : base("Given", [new DataTestKeywordWord("en", "Given")], []) { }

    /// <inheritdoc />
    public override IDataTestStepRole Role => DataTestStepRoles.Context;

    /// <inheritdoc />
    public override IReadOnlyList<DataTestPhrase> Phrases => _phrases ??=
    [
        new DataTestPhrase("the data set {dataSet}", [DataTestParameters.dataSet],
            arguments => new DataTestDataSetStep(arguments.Value<string>(DataTestParameters.dataSet))),
        new DataTestPhrase("a scratch container {container} with these rows", [DataTestParameters.container, DataTestParameters.rows],
            arguments => new DataTestScratchContainerStep(
                arguments.Value<string>(DataTestParameters.container), arguments.Value<DataTestTable>(DataTestParameters.rows))),
        new DataTestPhrase("a parameter {parameter} is {value}", [DataTestParameters.parameter, DataTestParameters.value],
            arguments => new DataTestParameterStep(
                arguments.Value<string>(DataTestParameters.parameter), arguments.Value<string>(DataTestParameters.value))),
        new DataTestPhrase("the connection {connection}", [DataTestParameters.connection],
            arguments => new DataTestConnectionStep(arguments.Value<string>(DataTestParameters.connection))),
    ];
}
