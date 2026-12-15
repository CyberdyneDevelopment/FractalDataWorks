using System;
using System.Threading;

namespace Fdw.Collections;

/// <summary>
/// The run-order bookkeeping behind the phase-invocation log lines: which collection is running a
/// given phase, and which option within it.
/// </summary>
/// <remarks>
/// <para>
/// Why this is a separate object rather than statics on the bases: static state on a generic base is
/// per-closed-generic, so a counter declared on <c>ServiceTypeCollectionBase&lt;TBase,TInterface&gt;</c>
/// would restart at 1 for every collection and answer nothing. The order a reader wants — "Connections
/// registered fourth, and MsSql was the second option inside it" — spans collections, so the counter
/// has to live somewhere non-generic that every closed generic shares.
/// </para>
/// <para>
/// One instance per phase, because the three phases run as three separate passes over the same
/// collections: Configure numbers its own pass, Register numbers its own, Initialize its own.
/// </para>
/// <para>
/// The numbers are held per flow of execution, not per process (FDW-9236): the state is an
/// <see cref="AsyncLocal{T}"/> made on first use on a flow, the way <see cref="ServiceTypePhaseForce"/> carries its flag. A host runs
/// its phases in sequence on one flow, so its log reads as it did; two passes at once in one process (two tests, two hosts) each
/// read their own numbers and names, and neither moves the other's. A collection's pass is a scope, <see cref="BeginCollection"/>,
/// which puts back what it found when it ends, so a collection reached inside another's pass does not rename or renumber the outer
/// pass's remaining options.
/// </para>
/// </remarks>
internal sealed class ServiceTypePhaseSequence
{
    private readonly AsyncLocal<PhaseFlow?> _flow = new();

    /// <summary>Gets the phase-1 sequence.</summary>
    internal static ServiceTypePhaseSequence Configure { get; } = new();

    /// <summary>Gets the phase-2 sequence.</summary>
    internal static ServiceTypePhaseSequence Register { get; } = new();

    /// <summary>Gets the phase-3 sequence.</summary>
    internal static ServiceTypePhaseSequence Initialize { get; } = new();

    /// <summary>
    /// Gets the collection currently running this phase on this flow, which the option-level lines name so an
    /// ordinal like "#2" is anchored to something.
    /// </summary>
    /// <remarks>
    /// An empty value is meaningful rather than missing: it says an option's phase ran without a
    /// collection collect around it — a direct invocation off the supported path — and that is exactly
    /// what the reader of such a line needs to know.
    /// </remarks>
    internal string CurrentCollectionName => Flow().CollectionName;

    /// <summary>
    /// Opens a collection's pass through this phase on this flow: claims the next collection number and restarts
    /// option numbering, so options are numbered within their collection rather than continuously.
    /// </summary>
    /// <param name="collectionName">The collection beginning this phase.</param>
    /// <param name="position">This collection's position in the phase on this flow.</param>
    /// <returns>The scope of the pass; disposing it puts back the collection name and option numbering it found.</returns>
    internal IDisposable BeginCollection(string collectionName, out int position)
    {
        var flow = Flow();
        var pass = new Pass(flow, flow.CollectionName, flow.Option);
        flow.CollectionName = collectionName;
        Interlocked.Exchange(ref flow.Option, 0);
        position = Interlocked.Increment(ref flow.Collection);
        return pass;
    }

    /// <summary>Claims the next option position within the collection currently running on this flow.</summary>
    /// <returns>The option's position within its collection.</returns>
    internal int NextOption() => Interlocked.Increment(ref Flow().Option);

    private PhaseFlow Flow()
    {
        var flow = _flow.Value;
        if (flow is null)
        {
            flow = new PhaseFlow();
            _flow.Value = flow;
        }

        return flow;
    }

    private sealed class PhaseFlow
    {
        internal int Collection;
        internal int Option;
        internal string CollectionName = string.Empty;
    }

    private sealed class Pass(PhaseFlow flow, string collectionName, int option) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            flow.CollectionName = collectionName;
            Interlocked.Exchange(ref flow.Option, option);
        }
    }
}
