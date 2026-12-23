using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>The Context role: a step that sets up what the scenario reads (Gherkin's Given).</summary>
[TypeOption(typeof(DataTestStepRoles), "Context")]
public sealed class ContextDataTestStepRole : DataTestStepRoleBase
{
    /// <summary>Initializes a new instance of the <see cref="ContextDataTestStepRole"/> class.</summary>
    public ContextDataTestStepRole()
        : base("Context", takesPredecessorKeyword: false) { }

    /// <inheritdoc />
    public override void Place(DataTestDialectWords words, string word) => words.AddContext(word);
}
