using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Abstractions.ScenarioOutcomeOptions;

/// <summary>A step has no step definition.</summary>
[TypeOption(typeof(ScenarioOutcomes), "Undefined")]
[ExcludeFromCodeCoverage]
public sealed class UndefinedScenarioOutcome : ScenarioOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="UndefinedScenarioOutcome"/> class.</summary>
    public UndefinedScenarioOutcome()
        : base("Undefined", "UNDEFINED", 4, "NotAutomated")
    {
    }
}
