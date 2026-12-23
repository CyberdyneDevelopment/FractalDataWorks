using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

/// <summary>Every step result of its last attempt, hooks included, passed.</summary>
[TypeOption(typeof(ScenarioOutcomes), "Passed")]
[ExcludeFromCodeCoverage]
public sealed class PassedScenarioOutcome : ScenarioOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="PassedScenarioOutcome"/> class.</summary>
    public PassedScenarioOutcome()
        : base("Passed", "PASSED", null, "Passing")
    {
    }
}
