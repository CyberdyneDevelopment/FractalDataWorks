using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

/// <summary>A step's definition is not written yet.</summary>
[TypeOption(typeof(ScenarioOutcomes), "Pending")]
[ExcludeFromCodeCoverage]
public sealed class PendingScenarioOutcome : ScenarioOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="PendingScenarioOutcome"/> class.</summary>
    public PendingScenarioOutcome()
        : base("Pending", "PENDING", 5, "NotAutomated")
    {
    }
}
