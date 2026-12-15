using Fdw.Collections;

namespace Fdw.Operations.Abstractions.TypeCollections.Execution;

/// <summary>
/// The kind of configuration an execution item executes (FDW-9505): a pipeline for a run, a schedule for a fire, none for the rest.
/// </summary>
/// <remarks>
/// An item type states its kind (<see cref="IExecutionItemType.SubjectKind"/>), so the tracker asks the type whether a create must state a subject rather than
/// listing the types that take one.
/// </remarks>
public interface IExecutionSubjectKind : ITypeOption<int, ExecutionSubjectKindBase>
{
    /// <summary>
    /// Gets a value indicating whether an item of a type of this kind states the Id of the configuration it executes. A create of such an item without one
    /// is refused, and a create of an item whose kind takes none is refused when it states one.
    /// </summary>
    bool TakesSubject { get; }
}
