using System.Collections.Generic;
using Fdw.Collections.Attributes;
using Fdw.Testing.DataTests.Abstractions;

namespace Fdw.Testing.DataTests.Abstractions.Tests.TestKeywords;

/// <summary>
/// A keyword this project adds as an option of <see cref="DataTestKeywords"/> (FDW-9686's done-when): <c>Verify "&lt;dataSet&gt;" has no
/// duplicate "&lt;column&gt;"</c>, an outcome. Nothing in the core changes for it; <see cref="TestTypeOptionRegistration"/> registers it.
/// </summary>
[TypeOption(typeof(DataTestKeywords), "Verify")]
public sealed class VerifyDataTestKeyword : DataTestKeywordBase
{
    private IReadOnlyList<DataTestPhrase>? _phrases;

    /// <summary>Initializes a new instance of the <see cref="VerifyDataTestKeyword"/> class.</summary>
    public VerifyDataTestKeyword()
        : base("Verify", [new DataTestKeywordWord("en", "Verify")], []) { }

    /// <inheritdoc />
    public override IDataTestStepRole Role => DataTestStepRoles.Outcome;

    /// <inheritdoc />
    public override IReadOnlyList<DataTestPhrase> Phrases => _phrases ??=
    [
        new DataTestPhrase("{dataSet} has no duplicate {column}", [DataTestParameters.dataSet, DataTestParameters.column],
            arguments => new DuplicateFreeStep(arguments.Value<string>(DataTestParameters.dataSet), arguments.Value<string>(DataTestParameters.column))),
    ];
}
