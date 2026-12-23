using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

/// <summary>Its steps were skipped: it ran nothing, so it is no proof either way.</summary>
[TypeOption(typeof(ScenarioOutcomes), "Skipped")]
[ExcludeFromCodeCoverage]
public sealed class SkippedScenarioOutcome : ScenarioOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="SkippedScenarioOutcome"/> class.</summary>
    public SkippedScenarioOutcome()
        : base("Skipped", "SKIPPED", 6, "NoEvidence")
    {
    }
}
