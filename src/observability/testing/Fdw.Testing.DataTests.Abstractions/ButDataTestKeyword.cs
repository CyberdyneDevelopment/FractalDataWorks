using System.Collections.Generic;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary><c>But</c>: continues the step before it, read by that step's keyword and with its role.</summary>
[TypeOption(typeof(DataTestKeywords), "But")]
public sealed class ButDataTestKeyword : DataTestKeywordBase
{
    /// <summary>Initializes a new instance of the <see cref="ButDataTestKeyword"/> class.</summary>
    public ButDataTestKeyword()
        : base("But", [new DataTestKeywordWord("en", "But")], []) { }

    /// <inheritdoc />
    public override IDataTestStepRole Role => DataTestStepRoles.Conjunction;

    /// <inheritdoc />
    /// <remarks>A conjunction has none: the keyword of the step before it reads it.</remarks>
    public override IReadOnlyList<DataTestPhrase> Phrases => [];
}
