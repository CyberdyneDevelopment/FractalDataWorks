using System;
using System.Threading;

namespace Fdw.Collections;

/// <summary>
/// Whether the collection phase now running was forced, carried beside the call so every body that runs inside the phase can read it (FDW-9201).
/// </summary>
/// <remarks>
/// <para>
/// A collection's <c>Configure</c>, <c>Register</c> and <c>Initialize</c> take <c>force</c>, which runs the phase again although it has run. The phase then runs the same phase of
/// each option, and an option that has run returns at once, so a forced collection phase that does not say so to its options re-runs the collection and none of them: a
/// second composition in one process, on a new builder, registered nothing and still reported success.
/// </para>
/// <para>
/// Why it is carried beside the call and not only passed by the default functions: a collection may replace its function (<c>Registration</c>, <c>Configuration</c>,
/// <c>Initialization</c>) or wrap it (<c>Append...</c>, <c>Prepend...</c>), and a replaced body may loop over the options itself, so a flag held by the defaults alone would be missing
/// from exactly the bodies that call the options by hand. Every body inside the phase reads <see cref="IsForced"/>, and the defaults pass it on.
/// </para>
/// <para>
/// It lives for the length of the phase and no longer: the scope that sets it restores the value it found when it ends, whether the phase returns or throws, so nothing after the
/// phase can see it. A collection or option that a forced phase reaches is forced too, whether or not its own call passed <c>force</c>: a forced phase exists so a second builder gets every service
/// again, and a collection that an option of a forced collection registers would otherwise leave that builder without its services. The state is the same when that inner phase ends, so the outer phase
/// is still forced. It is false when no phase is running.
/// </para>
/// </remarks>
public static class ServiceTypePhaseForce
{
    private static readonly AsyncLocal<bool> _forced = new();

    /// <summary>Gets a value indicating whether the collection phase now running on this flow of execution was forced.</summary>
    public static bool IsForced => _forced.Value;

    /// <summary>
    /// Says that the phase about to run is forced, or is not, until the returned scope is disposed.
    /// </summary>
    /// <remarks>
    /// Public because the collection bases that run phases are not all in this assembly: <c>ServiceTypeCollectionBase</c> calls it, and so does the endpoint collection base, and a consumer
    /// who writes a collection base of their own (the way the endpoint collection does) needs the same member to hand its phase's force to its options. Call it once, at the top of
    /// the phase, as <c>using var forced = ServiceTypePhaseForce.Begin(force || ServiceTypePhaseForce.IsForced);</c>, so a phase of yours run inside a forced one stays forced.
    /// It forces nothing by itself: an option or collection runs its phase again only when the phase that called it was run with <c>force</c> or inside one that was, the same flag every phase method already takes.
    /// A collection or option reached twice inside one forced phase runs twice, so reach each one once.
    /// A forced phase runs its options in sequence on the calling flow of execution: the state is an <see cref="AsyncLocal{T}"/> held for the length of the phase, so it is not for phases
    /// run in parallel.
    /// </remarks>
    /// <param name="force">True when the phase was run with <c>force</c>.</param>
    /// <returns>The scope that puts back what it found.</returns>
    public static IDisposable Begin(bool force)
    {
        var previous = _forced.Value;
        _forced.Value = force;
        return new Scope(previous);
    }

    private sealed class Scope(bool previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _forced.Value = previous;
        }
    }
}
