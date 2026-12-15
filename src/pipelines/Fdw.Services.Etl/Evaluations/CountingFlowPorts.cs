using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>The ports of one component with the rows read and written counted, for <see cref="FlowComponentEvaluation"/> (FDW-7477).</summary>
internal sealed class CountingFlowPorts : IFlowPorts
{
    private readonly IFlowPorts _inner;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, long> _written = new(StringComparer.OrdinalIgnoreCase);
    private long _read;

    public CountingFlowPorts(IFlowPorts inner)
    {
        _inner = inner;
    }

    public IFlowInput Input(string name) => new CountingFlowInput(_inner.Input(name), this);

    public IFlowOutput Output(string name) => new CountingFlowOutput(_inner.Output(name), this);

    public void Read(long rows) => Interlocked.Add(ref _read, rows);

    public void Wrote(string output, long rows)
    {
        lock (_gate)
        {
            _written[output] = _written.TryGetValue(output, out var before) ? before + rows : rows;
        }
    }

    /// <summary>The component's run (FDW-9496): the rows it read, passed on and rejected through these ports, how long it ran and the code it failed with.</summary>
    /// <param name="component">The component.</param>
    /// <param name="runTime">How long it ran.</param>
    /// <param name="failure">The failed result it ended with, or <see langword="null"/> when it did not fail.</param>
    /// <param name="subject">Which component of which run it is.</param>
    /// <returns>The component's run; its result code is absent when it did not fail or its failure carries no code.</returns>
    public ComponentRun RunOf(IFlowComponent component, TimeSpan runTime, IGenericResult? failure, ComponentRunSubject subject)
    {
        var errors = component is IFlowErrorOutputs outputs ? outputs.ErrorOutputs : [];
        long rejected;
        long passedOn;
        lock (_gate)
        {
            rejected = _written.Where(output => errors.Contains(output.Key, StringComparer.OrdinalIgnoreCase)).Sum(output => output.Value);
            passedOn = _written.Values.Sum() - rejected;
        }

        return new ComponentRun(
            subject.ComponentId, subject.Name, subject.TenantId, subject.RunId, subject.At,
            Interlocked.Read(ref _read), passedOn, rejected, runTime, RunEvaluationProgress.ResultCodeOf(failure));
    }
}
