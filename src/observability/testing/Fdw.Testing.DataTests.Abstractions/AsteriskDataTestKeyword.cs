using System.Collections.Generic;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// <c>*</c>: Gherkin's bullet, written the same in every language. It continues the step before it, read by that step's keyword and with its role.
/// </summary>
[TypeOption(typeof(DataTestKeywords), "Asterisk")]
public sealed class AsteriskDataTestKeyword : DataTestKeywordBase
{
    // CA1861: a constant array is a field, not an argument built at each call.
    private static readonly string[] Bullet = ["*"];

    /// <summary>Initializes a new instance of the <see cref="AsteriskDataTestKeyword"/> class.</summary>
    public AsteriskDataTestKeyword()
        : base("Asterisk", [], Bullet) { }

    /// <inheritdoc />
    public override IDataTestStepRole Role => DataTestStepRoles.Conjunction;

    /// <inheritdoc />
    /// <remarks>A conjunction has none: the keyword of the step before it reads it.</remarks>
    public override IReadOnlyList<DataTestPhrase> Phrases => [];
}
