using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The Action role: a step that does what the scenario tests (Gherkin's When).</summary>
[TypeOption(typeof(DataTestStepRoles), "Action")]
public sealed class ActionDataTestStepRole : DataTestStepRoleBase
{
    /// <summary>Initializes a new instance of the <see cref="ActionDataTestStepRole"/> class.</summary>
    public ActionDataTestStepRole()
        : base("Action", takesPredecessorKeyword: false) { }

    /// <inheritdoc />
    public override void Place(DataTestDialectWords words, string word) => words.AddAction(word);
}
