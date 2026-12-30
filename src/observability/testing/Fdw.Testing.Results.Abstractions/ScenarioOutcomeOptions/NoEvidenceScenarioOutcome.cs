using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

/// <summary>Its test case never ran to the end, never started, or a step of it has no result: the file says nothing of how it went.</summary>
[TypeOption(typeof(ScenarioOutcomes), "NoEvidence")]
[ExcludeFromCodeCoverage]
public sealed class NoEvidenceScenarioOutcome : ScenarioOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="NoEvidenceScenarioOutcome"/> class.</summary>
    public NoEvidenceScenarioOutcome()
        : base("NoEvidence", null, null, "NoEvidence")
    {
    }
}
