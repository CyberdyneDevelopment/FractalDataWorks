using System;

namespace Fdw.Services.Buffering;

/// <summary>
/// Marks a member of a <see cref="BufferedAttribute"/> interface that the generated writer calls straight through, not queued (FDW-9639): a member
/// whose caller needs its answer.
/// </summary>
/// <remarks>An inline call is not ordered with the queued calls: it runs at once, while calls made before it may still be waiting to be written.</remarks>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Event, AllowMultiple = false, Inherited = false)]
public sealed class InlineAttribute : Attribute
{
}
