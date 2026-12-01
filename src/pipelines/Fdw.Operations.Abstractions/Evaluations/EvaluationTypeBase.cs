using System.Collections.Generic;
using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Base class for the options of <see cref="EvaluationTypes"/> (FDW-3936), using the CRTP pattern.</summary>
public abstract class EvaluationTypeBase : TypeOptionBase<EvaluationTypeBase>, IEvaluation
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationTypeBase"/> class.</summary>
    /// <param name="name">The option name.</param>
    /// <param name="description">What the evaluation judges, as the console shows it.</param>
    protected EvaluationTypeBase(string name, string description)
        : base(name, name, description, "EvaluationTypes")
    {
    }

    /// <inheritdoc/>
    public abstract string SubjectKind { get; }

    /// <inheritdoc/>
    public abstract IReadOnlyList<EvaluationField> Fields { get; }

    /// <inheritdoc/>
    public virtual IReadOnlyList<EvaluationParameterDeclaration> Parameters => [];
}
