using Fdw.Collections;

namespace Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

/// <summary>Base for the outcomes a scenario's run can come to.</summary>
public abstract class ScenarioOutcomeBase : TypeOptionBase<ScenarioOutcomeBase>, IScenarioOutcome
{
    /// <summary>Initializes a new instance of the <see cref="ScenarioOutcomeBase"/> class.</summary>
    /// <param name="name">The outcome's name in the collection, which is also what a store keeps for a result.</param>
    /// <param name="stepStatus">The status a step result carries for it; none for no evidence.</param>
    /// <param name="precedence">Its place among the outcomes of a scenario with a step that did not pass; none for passed and no evidence.</param>
    /// <param name="group">The group of test points it counts toward: one of <c>PointGroups</c>.</param>
    protected ScenarioOutcomeBase(string name, string? stepStatus, int? precedence, string group)
        : base(name)
    {
        StepStatus = stepStatus;
        Precedence = precedence;
        Group = group;
    }

    /// <inheritdoc />
    public string Group { get; }

    /// <inheritdoc />
    public string? StepStatus { get; }

    /// <inheritdoc />
    public int? Precedence { get; }
}
