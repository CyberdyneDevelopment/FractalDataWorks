using System;

namespace Fdw.Operations.Tests.Steps;

/// <summary>One run row of a pipeline in LatestPipelineRuns.feature: when it was written, and the Id and state of its execution item (FDW-4350).</summary>
internal sealed record LatestRunRow(string Pipeline, DateTimeOffset At, Guid Id, string State);
