using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Execution;

/// <summary>
/// One event of a batch the tracker writes on a held item in one insert (FDW-9639, <see cref="IExecutionTracker.RecordEvents"/>). The tracker numbers it.
/// </summary>
/// <param name="EventType">The type of the event.</param>
/// <param name="Message">The event message.</param>
/// <param name="Data">The event data, or none.</param>
/// <param name="Actor">The user or system causing the event.</param>
public sealed record ExecutionEventEntry(string EventType, string? Message, IReadOnlyDictionary<string, object?>? Data, string? Actor);
