using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

/// <summary>
/// The outcomes a scenario's run can come to (FDW-9685, from TechCom's TC-1559). Passed only when it has step results and every one passed;
/// no evidence when its test case never ran to the end or a step has no result; otherwise the first of failed, unknown, ambiguous, undefined,
/// pending and skipped that a step of it came to.
/// </summary>
/// <remarks>
/// That order is the Gherkin authoring guide's: no Cucumber source gives one. A real failure outranks an unknown step, and an unknown step
/// outranks the rest, because nothing says what it means. It is declared here once, on each outcome's
/// <see cref="IScenarioOutcome.Precedence"/>, and read from nowhere else.
/// </remarks>
[TypeCollection(typeof(ScenarioOutcomeBase), typeof(IScenarioOutcome), typeof(ScenarioOutcomes))]
[ExcludeFromCodeCoverage]
public abstract partial class ScenarioOutcomes : TypeCollectionBase<ScenarioOutcomeBase, IScenarioOutcome>
{
}
