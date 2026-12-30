using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Base class for the options of <see cref="JudgmentOutcomes"/> (FDW-9499), using the CRTP pattern.</summary>
public abstract class JudgmentOutcomeBase : TypeOptionBase<JudgmentOutcomeBase>, IJudgmentOutcome
{
    /// <summary>Initializes a new instance of the <see cref="JudgmentOutcomeBase"/> class.</summary>
    /// <param name="name">The option name.</param>
    /// <param name="description">What the outcome means, as the console shows it.</param>
    protected JudgmentOutcomeBase(string name, string description)
        : base(name, name, description, "JudgmentOutcomes")
    {
    }
}
