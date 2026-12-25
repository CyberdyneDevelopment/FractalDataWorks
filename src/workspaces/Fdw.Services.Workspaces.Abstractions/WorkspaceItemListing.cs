namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>States where a workspace's list of the items of one type comes from. Every item type states one, so none is left without a list.</summary>
public readonly record struct WorkspaceItemListing
{
    private WorkspaceItemListing(bool readByOwnSource, string? partOf)
    {
        ReadByOwnSource = readByOwnSource;
        PartOf = partOf;
    }

    /// <summary>Gets the statement that the items are linked to the workspace by its own resource rows, so the workspaces package lists them.</summary>
    public static WorkspaceItemListing Linked { get; } = new(false, null);

    /// <summary>
    /// Gets the statement that each item names its workspace on its own row and the package that owns the type lists them, through the <c>IWorkspaceItemSource</c> it
    /// registers. Such an item is not attached and has no resource row.
    /// </summary>
    public static WorkspaceItemListing FromSource { get; } = new(true, null);

    /// <summary>Gets a value indicating whether the package that owns the type lists its items.</summary>
    public bool ReadByOwnSource { get; }

    /// <summary>Gets the name of the item type this one is a part of; null when it is a type of its own.</summary>
    public string? PartOf { get; }

    /// <summary>States that the items are parts of the items of another type: what a role may do with them, and whether a workspace may hold them, is what is said of that type.</summary>
    /// <param name="itemType">The name of the other type.</param>
    /// <returns>The statement.</returns>
    public static WorkspaceItemListing PartsOf(string itemType) => new(false, itemType);
}
