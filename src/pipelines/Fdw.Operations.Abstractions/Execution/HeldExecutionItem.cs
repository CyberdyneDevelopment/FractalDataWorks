using System;

namespace Fdw.Operations.Abstractions.Execution;

/// <summary>
/// An execution item a caller holds (FDW-9639): the tracker gave it when it created the item or read it for the caller to change
/// (<see cref="IExecutionTracker.Hold"/>), so the caller's reach was checked then. A change of a held item reads neither the item nor the caller's tenants again;
/// each change answers the item as it now is, which the caller holds from then on.
/// </summary>
public sealed class HeldExecutionItem
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HeldExecutionItem"/> class. Only the tracker makes one: holding is the proof that the caller's reach was
    /// checked, so a caller cannot state one itself.
    /// </summary>
    /// <param name="item">The item as it was last written or read.</param>
    /// <param name="tenantId">The tenant the item belongs to.</param>
    /// <param name="nextSequence">The number the item's next event takes, or null when others also write the item's events.</param>
    internal HeldExecutionItem(IExecutionItem item, Guid tenantId, int? nextSequence)
    {
        Item = item;
        TenantId = tenantId;
        NextSequence = nextSequence;
    }

    /// <summary>Gets the item as it was last written or read; its state is the one the next change starts from.</summary>
    public IExecutionItem Item { get; }

    /// <summary>Gets the tenant the item belongs to.</summary>
    public Guid TenantId { get; }

    /// <summary>
    /// Gets the number the item's next event takes: known when the caller created the item and is the only one that writes it, null for an item others also
    /// write (a run's own item), whose next number is read once for each batch.
    /// </summary>
    public int? NextSequence { get; }
}
