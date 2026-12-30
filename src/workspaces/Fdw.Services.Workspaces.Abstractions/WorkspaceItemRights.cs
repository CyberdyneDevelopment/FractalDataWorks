namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>What may be done with the items of one type in a workspace.</summary>
/// <param name="MayView">Whether the items are listed: that they are in the workspace, their names and who owns them.</param>
/// <param name="MayRead">Whether what an item holds may be read: a data set's rows, a document's file.</param>
/// <param name="MayAdd">Whether an item may be put in the workspace.</param>
/// <param name="MayManage">Whether an item in the workspace may be changed or taken out of it.</param>
public readonly record struct WorkspaceItemRights(bool MayView, bool MayRead, bool MayAdd, bool MayManage)
{
    /// <summary>Gets no right at all.</summary>
    public static WorkspaceItemRights None { get; }

    /// <summary>Gets every right.</summary>
    public static WorkspaceItemRights All { get; } = new(true, true, true, true);

    /// <summary>Adds the rights of another to these.</summary>
    /// <param name="other">The other rights.</param>
    /// <returns>What either gives.</returns>
    public WorkspaceItemRights With(WorkspaceItemRights other)
        => new(MayView || other.MayView, MayRead || other.MayRead, MayAdd || other.MayAdd, MayManage || other.MayManage);
}
