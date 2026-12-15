using System;

namespace Fdw.Services.Buffering;

/// <summary>
/// Marks an interface whose calls only record something (FDW-9639): a source generator writes <c>Buffered{Name}</c>, a decorator that queues each
/// call and writes the calls, in the order they were made, to the inner writer in the background.
/// </summary>
/// <remarks>
/// <para>
/// A queued call cannot hand its caller an answer, so each member returns nothing (<see langword="void"/>, a <c>Task</c> or a <c>ValueTask</c>) and
/// returns nothing through an <see langword="out"/> or <see langword="ref"/> parameter; a member that must answer is marked <see cref="InlineAttribute"/>
/// and is called straight through. Analyzer FDW084 refuses any other member, and FDW085 refuses the attribute on an interface marked
/// <see cref="MustStayInlineAttribute"/>.
/// </para>
/// <para>
/// The decorator is a <see cref="BufferedWriter{TService}"/>: where it writes is its <see cref="IBufferScope"/> (<see cref="BufferScopes"/>), and what a
/// call into a full queue does is its <see cref="IFullQueueRule"/> (<see cref="FullQueueRules"/>), which each registration states.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Interface, AllowMultiple = false, Inherited = false)]
public sealed class BufferedAttribute : Attribute
{
}
