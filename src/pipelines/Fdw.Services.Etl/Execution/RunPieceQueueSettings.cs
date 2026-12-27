using System;

namespace Fdw.Services.Etl.Execution;

/// <summary>What a run's <see cref="RunPieceQueue"/> holds and how long it is waited for.</summary>
/// <param name="Capacity">How many pieces may wait before the code that makes one waits for room; at least 1.</param>
/// <param name="SettleLimit">How long a wait for the pieces lasts.</param>
/// <param name="StreamRetention">How long the run's stream keeps its pieces, for a piece made outside the run's steps, which carries no such time; its write then reads no setting.</param>
internal sealed record RunPieceQueueSettings(int Capacity, TimeSpan SettleLimit, TimeSpan? StreamRetention);
