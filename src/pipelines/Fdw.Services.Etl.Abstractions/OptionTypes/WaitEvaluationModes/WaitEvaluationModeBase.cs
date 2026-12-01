using System.Collections.Generic;
using Fdw.Collections;

namespace Fdw.Services.Etl.Abstractions.OptionTypes;

/// <summary>
/// Base class for the options of <see cref="WaitEvaluationModes"/>, using the CRTP pattern.
/// </summary>
public abstract class WaitEvaluationModeBase : TypeOptionBase<WaitEvaluationModeBase>, IWaitEvaluationMode
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WaitEvaluationModeBase"/> class.
    /// </summary>
    /// <param name="name">The option name.</param>
    /// <param name="description">What the mode means, as the console shows it beside the option.</param>
    /// <param name="inheritsFromParent">Whether the level takes the evaluations of the level above it.</param>
    /// <param name="statesEvaluations">Whether the level states evaluations of its own.</param>
    protected WaitEvaluationModeBase(string name, string description, bool inheritsFromParent, bool statesEvaluations)
        : base(name, name, description, "WaitEvaluationModes")
    {
        InheritsFromParent = inheritsFromParent;
        StatesEvaluations = statesEvaluations;
        RequiredProperties = statesEvaluations ? [EvaluationsProperty] : [];
    }

    /// <summary>The name of the property that carries the evaluations of a level that states some.</summary>
    public const string EvaluationsProperty = "evaluations";

    /// <inheritdoc/>
    public bool InheritsFromParent { get; }

    /// <inheritdoc/>
    public bool StatesEvaluations { get; }

    /// <inheritdoc/>
    public abstract IReadOnlyList<string> Levels { get; }

    /// <summary>Gets the properties a level of this mode carries beyond its mode: the evaluations, when it states some. The type-collection route lists it for the console.</summary>
    public IReadOnlyList<string> ExpectedProperties => RequiredProperties;

    /// <summary>Gets the properties a level of this mode must carry.</summary>
    public IReadOnlyList<string> RequiredProperties { get; }
}
