using System;
using Fdw.Collections;

namespace Fdw.Operations.Abstractions.TypeCollections.Execution;

/// <summary>
/// Base class for execution item types using the CRTP pattern.
/// Defines the hierarchy: Workflow → Job → Stage → Step → Task.
/// </summary>
/// <remarks>
/// <para>
/// The hierarchy supports flexible containment: any type can contain any type at a lower hierarchy level.
/// This allows workflows to directly contain tasks without intermediate levels, or to use the full
/// hierarchy as needed.
/// </para>
/// </remarks>
public abstract class ExecutionItemTypeBase : TypeOptionBase<ExecutionItemTypeBase>, IExecutionItemType
{
    /// <summary>
    /// Initializes a new instance for the Empty sentinel.
    /// </summary>
    protected ExecutionItemTypeBase()
        : base(0, "NotFound", "TypeOptions:NotFound", "Not Found", "Unknown execution item type", null)
    {
        HierarchyLevel = -1;
        CanHaveChildren = false;
        CanHaveParent = false;
        CanContainSelf = false;
        SubjectKind = ExecutionSubjectKinds.NotFound;
        HandsWorkOn = false;
        ChangePermission = string.Empty;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ExecutionItemTypeBase"/> class.
    /// </summary>
    /// <param name="name">Name of the type (must match TypeOption attribute).</param>
    /// <param name="displayName">Display name for UI presentation.</param>
    /// <param name="hierarchyLevel">Level in the hierarchy (0 = root).</param>
    /// <param name="canHaveChildren">Whether this type can have children.</param>
    /// <param name="canHaveParent">Whether this type can have a parent.</param>
    /// <param name="canContainSelf">Whether an item of this type can contain another item of the same type (a Job that starts a Job).</param>
    /// <param name="subjectKind">The kind of configuration an item of this type executes (FDW-9505), an <see cref="ExecutionSubjectKinds"/> option.</param>
    /// <param name="handsWorkOn">Whether an item of this type hands its work on to the item it starts (FDW-9505); see <see cref="IExecutionItemType.HandsWorkOn"/>.</param>
    /// <param name="changePermission">The permission a caller requires to cancel, pause or resume a run of this type.</param>
    protected ExecutionItemTypeBase(
        string name,
        string displayName,
        int hierarchyLevel,
        bool canHaveChildren,
        bool canHaveParent,
        bool canContainSelf,
        IExecutionSubjectKind subjectKind,
        bool handsWorkOn,
        string changePermission)
        : base(name, $"TypeOptions:{name}", displayName, $"Execution item type: {name}", null)
    {
        HierarchyLevel = hierarchyLevel;
        CanHaveChildren = canHaveChildren;
        CanHaveParent = canHaveParent;
        CanContainSelf = canContainSelf;
        SubjectKind = subjectKind;
        HandsWorkOn = handsWorkOn;
        ChangePermission = changePermission;
    }

    /// <inheritdoc />
    public int HierarchyLevel { get; }

    /// <inheritdoc />
    public bool CanHaveChildren { get; }

    /// <inheritdoc />
    public bool CanHaveParent { get; }

    /// <inheritdoc />
    public bool CanContainSelf { get; }

    /// <inheritdoc />
    public IExecutionSubjectKind SubjectKind { get; }

    /// <inheritdoc />
    public bool HandsWorkOn { get; }

    /// <inheritdoc />
    public string ChangePermission { get; }

    /// <inheritdoc />
    public bool CanContain(IExecutionItemType childType)
    {
        // Cannot contain if this type doesn't support children
        if (!CanHaveChildren)
        {
            return false;
        }

        // Cannot contain if child type doesn't support having a parent
        if (childType == null || !childType.CanHaveParent)
        {
            return false;
        }

        // Flexible containment: any type can contain any type at a lower hierarchy level
        // This allows Workflow to directly contain Task, or use full hierarchy as needed
        // A type that states it nests (a Job: a pipeline run that starts another) may also contain its own type.
        return childType.HierarchyLevel > HierarchyLevel
            || (CanContainSelf && string.Equals(childType.Name, Name, StringComparison.Ordinal));
    }
}
