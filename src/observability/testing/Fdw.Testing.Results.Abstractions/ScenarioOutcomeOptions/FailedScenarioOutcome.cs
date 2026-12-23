using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

/// <summary>A step or hook of it failed: the one outcome that says the code is wrong.</summary>
[TypeOption(typeof(ScenarioOutcomes), "Failed")]
[ExcludeFromCodeCoverage]
public sealed class FailedScenarioOutcome : ScenarioOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="FailedScenarioOutcome"/> class.</summary>
    public FailedScenarioOutcome()
        : base("Failed", "FAILED", 1, "Failing")
    {
    }
}
