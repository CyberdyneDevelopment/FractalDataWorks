using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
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

    /// <summary>The figures of the component's run, named as <see cref="ComponentIoEvaluationType"/> names them.</summary>
    public Dictionary<string, object?> Figures(IFlowComponent component, TimeSpan runTime, IGenericResult? failure)
    {
        var errors = component is IFlowErrorOutputs outputs ? outputs.ErrorOutputs : [];
        long rejected;
        long passedOn;
        lock (_gate)
        {
            rejected = _written.Where(output => errors.Contains(output.Key, StringComparer.OrdinalIgnoreCase)).Sum(output => output.Value);
            passedOn = _written.Values.Sum() - rejected;
        }

        var figures = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [ComponentIoEvaluationType.RowsIn] = Interlocked.Read(ref _read),
            [ComponentIoEvaluationType.RowsOut] = passedOn,
            [ComponentIoEvaluationType.Rejected] = rejected,
            [ComponentIoEvaluationType.RunTime] = runTime,
        };
        if (RunEvaluationProgress.ResultCodeOf(failure) is { } code)
        {
            figures[ComponentIoEvaluationType.ResultCode] = code;
        }

        return figures;
    }
}
