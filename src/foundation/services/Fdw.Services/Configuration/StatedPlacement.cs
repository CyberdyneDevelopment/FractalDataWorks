using System;
using System.Threading;

namespace Fdw.Services.Configuration;

/// <summary>
/// The place a write states for the member it makes (FDW-9475): an owning workspace named on a create request. While the scope is open, the first member of the stated kind a placed
/// provider makes in it is placed there: the place is read and judged before the unit of work opens (<see cref="IConfigurationPlacement.ResolvePlace"/>), then written through <see cref="IConfigurationPlacement.PlaceIn"/> in the unit that makes it, and the placement of a member with no stated place does not run.
/// </summary>
/// <remarks>
/// A create endpoint opens it around its save: <c>using (StatedPlacement.State(request.OwningWorkspace, "DataStore"))</c>. Nothing stated opens nothing, and the member is placed as it
/// was before. The statement is for one kind, the placement kind of the provider that makes the thing the request creates, and is taken once: a member of another kind the same save
/// makes (a data set a pipeline save writes) and a second member of the kind are placed as they would be with no statement. A stated place that is refused refuses the member;
/// it never falls back to the place a member with no statement goes.
/// </remarks>
public sealed class StatedPlacement : IDisposable
{
    private static readonly AsyncLocal<StatedPlacement?> Ambient = new();

    private readonly StatedPlacement? _outer;

    private StatedPlacement(string place, string kind)
    {
        Place = place;
        Kind = kind;
        _outer = Ambient.Value;
        Ambient.Value = this;
    }

    /// <summary>Gets the place the write states, as its caller named it.</summary>
    public string Place { get; }

    /// <summary>Gets the placement kind the statement is for (<see cref="IPlacedConfigurationProvider{TImplementationConfiguration}.PlacementKind"/>).</summary>
    public string Kind { get; }

    /// <summary>Gets whether a placement has taken the statement.</summary>
    public bool Taken { get; private set; }

    /// <summary>Gets the workspace the place was read as, before the unit that makes the member opened; <see langword="null"/> until it was (<see cref="IConfigurationPlacement.ResolvePlace"/>).</summary>
    public Guid? WorkspaceId { get; private set; }

    /// <summary>Opens the statement of <paramref name="place"/> for the member of <paramref name="kind"/> the writes that follow make, until it is disposed.</summary>
    /// <param name="place">The place the request states; <see langword="null"/> when it states none, and then nothing is opened.</param>
    /// <param name="kind">The placement kind of the thing the request creates.</param>
    /// <returns>The open statement, or <see langword="null"/> when nothing is stated.</returns>
    public static StatedPlacement? State(string? place, string kind) => place is null ? null : new StatedPlacement(place, kind);

    /// <summary>Takes the open statement for a member of <paramref name="kind"/>, once: the first such member gets it, every later one gets <see langword="null"/>.</summary>
    /// <param name="kind">The placement kind of the member being made.</param>
    /// <returns>The statement not yet taken, or <see langword="null"/> when none is open for that kind.</returns>
    internal static StatedPlacement? Take(string kind)
    {
        if (Ambient.Value is not { Taken: false } open || !string.Equals(open.Kind, kind, StringComparison.Ordinal))
            return null;

        open.Taken = true;
        return open;
    }

    /// <summary>Gets the open statement for a member of <paramref name="kind"/> that no placement has taken, without taking it: read before the unit opens, to resolve its place.</summary>
    /// <param name="kind">The placement kind of the member about to be made.</param>
    /// <returns>The statement, or <see langword="null"/> when none is open for that kind.</returns>
    internal static StatedPlacement? Pending(string kind)
        => Ambient.Value is { Taken: false } open && string.Equals(open.Kind, kind, StringComparison.Ordinal) ? open : null;

    /// <summary>Records the workspace the stated place was read as, so the placement in the unit only writes.</summary>
    /// <param name="workspaceId">The workspace.</param>
    internal void Resolved(Guid workspaceId) => WorkspaceId = workspaceId;

    /// <inheritdoc />
    public void Dispose() => Ambient.Value = _outer;
}
