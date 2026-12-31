using Fdw.Collections;
using Fdw.Services.Abstractions;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Base class for the options of <see cref="EvaluationSubjectKinds"/> (FDW-3936), using the CRTP pattern.</summary>
public abstract class EvaluationSubjectKindBase : TypeOptionBase<EvaluationSubjectKindBase>, IEvaluationSubjectKind
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationSubjectKindBase"/> class.</summary>
    /// <param name="name">The option name; the kind an evaluation link and an <see cref="Fdw.Operations.Abstractions.Policies.IEvaluationSubject"/> state.</param>
    /// <param name="description">What the kind is.</param>
    /// <param name="pathName">The path (schema) of the link table.</param>
    /// <param name="containerName">The name of the link table.</param>
    protected EvaluationSubjectKindBase(string name, string description, string pathName, string containerName)
        : base(name, name, description, "EvaluationSubjectKinds")
    {
        PathName = pathName;
        ContainerName = containerName;
    }

    /// <inheritdoc/>
    public string PathName { get; }

    /// <inheritdoc/>
    public string ContainerName { get; }

    /// <inheritdoc />
    /// <remarks>Required of every option: an option that states none does not compile, so none is left unchecked by accident.</remarks>
    public abstract Citation Cites { get; }

    /// <inheritdoc />
    public virtual bool ChangeTakesARight => false;
}
