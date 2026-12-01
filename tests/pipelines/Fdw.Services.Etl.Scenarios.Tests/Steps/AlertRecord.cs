using System;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>One escalation alert as the host answers it.</summary>
internal sealed record AlertRecord(Guid Id, string EvaluationName, string State, int CurrentLevel, string Message);
