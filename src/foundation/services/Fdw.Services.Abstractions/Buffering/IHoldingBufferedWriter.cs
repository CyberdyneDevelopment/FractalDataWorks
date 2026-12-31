using System.Threading.Tasks;
using Fdw.Abstractions;

namespace Fdw.Services.Buffering;

/// <summary>
/// An inner writer of a <see cref="BufferedWriter{TService}"/> that writes the calls of one pass together: when more than one call waits, the buffered writer
/// tells it a pass begins (<see cref="HoldWrites"/>), writes it every call that waits, in order, and then has it write what it held
/// (<see cref="WriteHeld"/>). No call waits for one made later: a pass holds only the calls already queued, and ends when they are written to the inner writer.
/// </summary>
/// <remarks>
/// The calls of a pass count as written once <see cref="WriteHeld"/> ends, so a flush or a drain waits for what the inner writer held too. An inner writer
/// that does not implement this is given one call at a time, as before.
/// </remarks>
public interface IHoldingBufferedWriter
{
    /// <summary>Begins a pass: the calls written until <see cref="WriteHeld"/> may be held and written together.</summary>
    void HoldWrites();

    /// <summary>Ends the pass: writes what the pass held, in the order of its calls.</summary>
    /// <returns>A task that completes when what the pass held is written.</returns>
    [RunsToCompletion("The records are of steps that already ran; a stop would leave them missing.")]
    Task WriteHeld();
}
