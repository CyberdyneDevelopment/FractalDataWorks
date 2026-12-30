using Fdw.Collections;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// The role of a data test step in its scenario (FDW-9686): what Given, When and Then are for the Cucumber messages (context, action, outcome),
/// or a conjunction (And, But, <c>*</c>) that takes the keyword of the step before it.
/// </summary>
public interface IDataTestStepRole : ITypeOption<int, IDataTestStepRole>
{
    /// <summary>Gets whether a step of this role is read by the keyword of the step before it, as Gherkin's And and But are.</summary>
    bool TakesPredecessorKeyword { get; }

    /// <summary>Puts a keyword word of this role in the slot of the Gherkin dialect the Cucumber parser reads it from.</summary>
    /// <param name="words">The dialect's step words, for one language.</param>
    /// <param name="word">The keyword's word, as a person writes it (no trailing space).</param>
    void Place(DataTestDialectWords words, string word);
}
