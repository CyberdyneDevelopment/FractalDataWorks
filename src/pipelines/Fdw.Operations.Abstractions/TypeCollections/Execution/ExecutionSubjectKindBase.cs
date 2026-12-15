using Fdw.Collections;

namespace Fdw.Operations.Abstractions.TypeCollections.Execution;

/// <summary>
/// Base class for the options of <see cref="ExecutionSubjectKinds"/> (FDW-9505), using the CRTP pattern.
/// </summary>
public abstract class ExecutionSubjectKindBase : TypeOptionBase<ExecutionSubjectKindBase>, IExecutionSubjectKind
{
    /// <summary>
    /// Initializes a new instance for the Empty sentinel.
    /// </summary>
    protected ExecutionSubjectKindBase()
        : base(0, "NotFound", "TypeOptions:NotFound", "Not Found", "Unknown execution subject kind", null)
    {
        TakesSubject = false;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ExecutionSubjectKindBase"/> class.
    /// </summary>
    /// <param name="name">Name of the kind (must match the TypeOption attribute).</param>
    /// <param name="displayName">Display name for UI presentation.</param>
    /// <param name="takesSubject">Whether an item of a type of this kind states the Id of the configuration it executes.</param>
    protected ExecutionSubjectKindBase(string name, string displayName, bool takesSubject)
        : base(name, $"TypeOptions:{name}", displayName, $"Execution subject kind: {name}", null)
    {
        TakesSubject = takesSubject;
    }

    /// <inheritdoc />
    public bool TakesSubject { get; }
}
