using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

/// <summary>A step matched more than one step definition.</summary>
[TypeOption(typeof(ScenarioOutcomes), "Ambiguous")]
[ExcludeFromCodeCoverage]
public sealed class AmbiguousScenarioOutcome : ScenarioOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="AmbiguousScenarioOutcome"/> class.</summary>
    public AmbiguousScenarioOutcome()
        : base("Ambiguous", "AMBIGUOUS", 3, "Failing")
    {
    }
}
