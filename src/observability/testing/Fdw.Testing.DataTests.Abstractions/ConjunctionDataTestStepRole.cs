using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The Conjunction role: a step that continues the step before it with that step's keyword and role (Gherkin's And, But and <c>*</c>).</summary>
[TypeOption(typeof(DataTestStepRoles), "Conjunction")]
public sealed class ConjunctionDataTestStepRole : DataTestStepRoleBase
{
    /// <summary>Initializes a new instance of the <see cref="ConjunctionDataTestStepRole"/> class.</summary>
    public ConjunctionDataTestStepRole()
        : base("Conjunction", takesPredecessorKeyword: true) { }

    /// <inheritdoc />
    public override void Place(DataTestDialectWords words, string word) => words.AddConjunction(word);
}
