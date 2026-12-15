using Fdw.Collections;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>Base for the states of a note's subject label (FDW-8978).</summary>
/// <remarks>
/// Why a state beside the label: an absent label alone cannot say whether nothing looked it up or the subject is gone, and a client that reads
/// "absent" as "deleted" is wrong whenever the owning package states no label. Nothing persists the option's id; the name is what the wire carries.
/// </remarks>
public abstract class WorkspaceSubjectLabelStateBase : TypeOptionBase<WorkspaceSubjectLabelStateBase>, IWorkspaceSubjectLabelState
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceSubjectLabelStateBase"/> class.</summary>
    /// <remarks>Used only by the source generator's Empty sentinel; a real option always supplies its name.</remarks>
    protected WorkspaceSubjectLabelStateBase()
        : this(string.Empty)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WorkspaceSubjectLabelStateBase"/> class.</summary>
    /// <param name="name">The state name, as the wire carries it.</param>
    protected WorkspaceSubjectLabelStateBase(string name)
        : base(name)
    {
    }
}
