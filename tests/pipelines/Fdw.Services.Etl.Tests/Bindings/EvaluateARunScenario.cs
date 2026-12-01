using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Evaluations;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>What one scenario of evaluating a run holds.</summary>
internal sealed class EvaluateARunScenario
{
    public ScriptedEvaluator Evaluator { get; } = new();

    /// <summary>How long the run waits for its evaluations once it has ended; a scenario whose evaluations do not answer shortens it.</summary>
    public TimeSpan DrainLimit { get; set; } = TimeSpan.FromSeconds(30);

    public RunEvaluationFindings Findings { get; } = new();

    public string Source { get; set; } = string.Empty;

    public string Sink { get; set; } = string.Empty;

    public int Rows { get; set; }

    public IGenericResult? CalledAnswers { get; set; }

    public IFlowComponent? Component { get; set; }

    public IGenericResult? Run { get; set; }

    public IGenericResult<EvaluationFindings>? Judged { get; set; }

    public IGenericResult? Evaluation { get; set; }

    public Guid TenantId { get; } = Guid.Parse("66666666-6666-4666-8666-666666666661");

    public IDictionary<string, Guid> Ids { get; } = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
}
