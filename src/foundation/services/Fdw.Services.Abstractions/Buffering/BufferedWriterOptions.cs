using System;

namespace Fdw.Services.Buffering;

/// <summary>
/// What a buffered writer's registration states (FDW-9639): what a call into its full queue does, and the two tuning values its service type option
/// declares and resolves at registration (the queue's capacity and the drain limit).
/// </summary>
/// <param name="FullQueueRule">What a call into the full queue does: no default, the registration states it.</param>
/// <param name="Capacity">How many calls the queue holds before the rule applies; at least 1.</param>
/// <param name="DrainLimit">How long the scope's end waits for the queue to be written before it gives up and says how many were not.</param>
public sealed record BufferedWriterOptions(IFullQueueRule FullQueueRule, int Capacity, TimeSpan DrainLimit);
