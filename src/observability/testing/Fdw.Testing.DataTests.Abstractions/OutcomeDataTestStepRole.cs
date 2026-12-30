using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The Outcome role: a step that states what must hold afterwards (Gherkin's Then).</summary>
[TypeOption(typeof(DataTestStepRoles), "Outcome")]
public sealed class OutcomeDataTestStepRole : DataTestStepRoleBase
{
    /// <summary>Initializes a new instance of the <see cref="OutcomeDataTestStepRole"/> class.</summary>
    public OutcomeDataTestStepRole()
        : base("Outcome", takesPredecessorKeyword: false) { }

    /// <inheritdoc />
    public override void Place(DataTestDialectWords words, string word) => words.AddOutcome(word);
}
