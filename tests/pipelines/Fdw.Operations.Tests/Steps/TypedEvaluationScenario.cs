using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;

namespace Fdw.Operations.Tests.Steps;

/// <summary>What one scenario of TypedEvaluations.feature holds between its steps: the definition under test, the answer of the check, and the typed view when it was made.</summary>
internal sealed class TypedEvaluationScenario
{
    /// <summary>Gets or sets the definition the scenario starts from.</summary>
    public IEvaluationDefinition? Definition { get; set; }

    /// <summary>Gets or sets the answer of the check.</summary>
    public IGenericResult? Last { get; set; }

    /// <summary>Gets or sets the typed view, when the check made it.</summary>
    public object? View { get; set; }
}
