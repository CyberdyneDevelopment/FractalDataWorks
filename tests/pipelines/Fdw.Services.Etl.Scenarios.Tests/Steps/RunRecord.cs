using System;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The record of a run that ended.</summary>
internal sealed record RunRecord(Guid ExecutionId, string State, string? ResultCode, string? ResultMessage);
