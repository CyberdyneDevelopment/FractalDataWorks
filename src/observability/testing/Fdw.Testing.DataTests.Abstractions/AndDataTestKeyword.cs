using System.Collections.Generic;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary><c>And</c>: continues the step before it, read by that step's keyword and with its role.</summary>
[TypeOption(typeof(DataTestKeywords), "And")]
public sealed class AndDataTestKeyword : DataTestKeywordBase
{
    /// <summary>Initializes a new instance of the <see cref="AndDataTestKeyword"/> class.</summary>
    public AndDataTestKeyword()
        : base("And", [new DataTestKeywordWord("en", "And")], []) { }

    /// <inheritdoc />
    public override IDataTestStepRole Role => DataTestStepRoles.Conjunction;

    /// <inheritdoc />
    /// <remarks>A conjunction has none: the keyword of the step before it reads it.</remarks>
    public override IReadOnlyList<DataTestPhrase> Phrases => [];
}
