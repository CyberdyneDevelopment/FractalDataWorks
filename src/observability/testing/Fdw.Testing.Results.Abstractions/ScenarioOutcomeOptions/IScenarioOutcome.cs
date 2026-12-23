using Fdw.Collections;

namespace Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

/// <summary>What one scenario's run came to (FDW-9685, from TechCom's TC-1559): derived from its step results, since Cucumber Messages carries no status for a scenario.</summary>
public interface IScenarioOutcome : ITypeOption<int, ScenarioOutcomeBase>
{
    /// <summary>Gets the status a step result carries for it in Cucumber Messages (PASSED, FAILED...); none for no evidence, which no step says.</summary>
    string? StepStatus { get; }

    /// <summary>
    /// Gets its place among the outcomes a scenario with a step that did not pass can come to, the first that applies winning: 1 is
    /// FAILED. None for passed and for no evidence, which are not chosen by that order.
    /// </summary>
    int? Precedence { get; }

    /// <summary>Gets the group of test points it counts toward: Passing, Failing, NotAutomated or NoEvidence, a <c>PointGroups</c> name.</summary>
    string Group { get; }
}
