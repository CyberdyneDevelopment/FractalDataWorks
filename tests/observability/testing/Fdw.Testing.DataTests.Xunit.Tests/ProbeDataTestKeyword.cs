using Fdw.Collections.Attributes;
using Fdw.Testing.DataTests.Abstractions;

namespace Fdw.Testing.DataTests.Xunit.Tests;

/// <summary>A keyword this test project adds to the collection; the build fails if the step check does not read it.</summary>
[TypeOption(typeof(DataTestKeywords), "Probe")]
public sealed class ProbeDataTestKeyword : DataTestKeywordBase
{
    public ProbeDataTestKeyword()
        : base("Probe", [new DataTestKeywordWord("en", "Probe")], []) { }

    public override IDataTestStepRole Role => DataTestStepRoles.Context;

    public override IReadOnlyList<DataTestPhrase> Phrases =>
    [
        new DataTestPhrase("the data set {dataSet}", [DataTestParameters.dataSet],
            arguments => new DataTestDataSetStep(arguments.Value<string>(DataTestParameters.dataSet))),
    ];
}
