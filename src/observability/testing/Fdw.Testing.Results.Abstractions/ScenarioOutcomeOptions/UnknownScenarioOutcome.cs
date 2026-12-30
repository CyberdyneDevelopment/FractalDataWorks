using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

/// <summary>A step's status is unknown to the formatter: nothing says what it means, so it outranks every outcome but a failure.</summary>
[TypeOption(typeof(ScenarioOutcomes), "Unknown")]
[ExcludeFromCodeCoverage]
public sealed class UnknownScenarioOutcome : ScenarioOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="UnknownScenarioOutcome"/> class.</summary>
    public UnknownScenarioOutcome()
        : base("Unknown", "UNKNOWN", 2, "NoEvidence")
    {
    }
}
