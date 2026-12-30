using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Transforms;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Flow;

/// <summary>
/// A lookup: brings columns from a reference input onto each row of the main input, by key (FDW-1386). SSIS Lookup, with the
/// reference as a second input node rather than a query of its own.
/// </summary>
/// <remarks>
/// <para>
/// The reference input is read into a hash table first; the main input then streams past it. A row with a match leaves through
/// <c>output</c> with the brought columns added. A row with no match goes to the unmatched output the <see cref="FlowUnmatched"/>
/// names, or fails the run; it is never sent on with nulls in the columns it was supposed to get.
/// </para>
/// <para>
/// Why duplicate reference keys fail: which of two reference rows a row should receive is a choice the lookup would be making
/// for the author. The reference is made unique first (a Distinct or Latest-by component) or the lookup is not the right component.
/// </para>
/// </remarks>
public sealed class FlowLookup : IFlowComponent
{
    /// <summary>The name of the main input node.</summary>
    public const string InputName = "input";

    /// <summary>The name of the reference input node.</summary>
    public const string ReferenceName = "reference";

    /// <summary>The name of the matched output node.</summary>
    public const string OutputName = "output";

    private readonly List<string> _keys;
    private readonly List<string> _referenceKeys;
    private readonly IReadOnlyList<FlowFieldMap> _bring;
    private readonly FlowUnmatched _unmatched;
    private readonly int _batchSize;
    private readonly KeyValuesComparer _comparer;
    private readonly ILogger<Graphs.Building.FlowBuildContext> _logger;

    /// <summary>Initializes a new instance of the <see cref="FlowLookup"/> class.</summary>
    /// <param name="name">The component's name.</param>
    /// <param name="keys">The key fields of the main rows; at least one.</param>
    /// <param name="referenceKeys">The key fields of the reference rows, in the same order and number.</param>
    /// <param name="bring">The columns brought across: each target field from a field of the reference row; at least one.</param>
    /// <param name="unmatched">What happens to a row with no reference row.</param>
    /// <param name="batchSize">How many rows go in an output batch; at least one.</param>
    /// <param name="ignoreCase">Whether key text that differs only in case matches: the server's choice (<c>IInMemoryJoinPolicy</c>, FDW-8053).</param>
    /// <param name="logger">The logger.</param>
    public FlowLookup(
        string name,
        IReadOnlyList<string> keys,
        IReadOnlyList<string> referenceKeys,
        IReadOnlyList<FlowFieldMap> bring,
        FlowUnmatched unmatched,
        int batchSize,
        bool ignoreCase,
        ILogger<Graphs.Building.FlowBuildContext>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
        if (keys.Count == 0 || keys.Count != referenceKeys.Count)
        {
            throw new ArgumentException("A lookup states at least one key field and the same number on each side.", nameof(keys));
        }

        if (bring.Count == 0 || bring.Any(map => map.IsConstant))
        {
            throw new ArgumentException("A lookup brings at least one column, each from a field of the reference row.", nameof(bring));
        }

        if (unmatched.Output is not null && string.Equals(unmatched.Output, OutputName, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"The unmatched output cannot be named '{OutputName}'.", nameof(unmatched));
        }

        Name = name;
        _keys = [.. keys];
        _referenceKeys = [.. referenceKeys];
        _bring = bring;
        _unmatched = unmatched;
        _batchSize = batchSize;
        _comparer = new KeyValuesComparer(ignoreCase);
        Outputs = unmatched.Output is null ? [OutputName] : [OutputName, unmatched.Output];
        _logger = logger ?? NullLogger<Graphs.Building.FlowBuildContext>.Instance;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> Inputs => [InputName, ReferenceName];

    /// <inheritdoc />
    public IReadOnlyList<string> Outputs { get; }

    /// <inheritdoc />
    [ReturnsResultCodes(20907, 90002, 91010)]
    [ReturnsResultCodeRange(20914, 20916)]
    public async Task<Result> Run(IFlowPorts ports, CancellationToken cancellationToken = default)
    {
        // The reference table and what the pump takes for the main input while it is built are held by the lookup until it ends (FDW-5231).
        var held = FlowHeld.Of(ports);
        try
        {
            return await Look(ports, held, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            held?.ReleaseAll();
        }
    }

    [ReturnsResultCodes(20907, 90002, 91010)]
    [ReturnsResultCodeRange(20914, 20916)]
    private async Task<Result> Look(IFlowPorts ports, FlowHeldGauge? held, CancellationToken cancellationToken)
    {
        var main = FlowInputPump.Start(ports.Input(InputName), held, cancellationToken);
        var table = await BuildReference(ports.Input(ReferenceName), held, cancellationToken).ConfigureAwait(false);
        if (!table.HasSucceeded(out var tableValue))
        {
            return table.PassUp();
        }

        var matched = new FlowBatchWriter(ports.Output(OutputName), _batchSize);
        var unmatched = _unmatched.Output is null
            ? null
            : new FlowBatchWriter(ports.Output(_unmatched.Output), _batchSize);
        var looked = await Stream(main, tableValue!, matched, unmatched, cancellationToken).ConfigureAwait(false);
        await main.Completion.ConfigureAwait(false);
        if (!looked.IsSuccess)
        {
            return looked;
        }

        // A failed flush of the unmatched rows fails the step, as the matched rows' does (FDW-8872).
        if (unmatched is not null)
        {
            var flushed = await unmatched.Flush(cancellationToken).ConfigureAwait(false);
            if (!flushed.IsSuccess)
            {
                return flushed;
            }
        }

        return await matched.Flush(cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodes(20907, 20915)]
    private async Task<Result<Dictionary<object?[], IDictionary<string, object?>>>> BuildReference(
        IFlowInput input, FlowHeldGauge? held, CancellationToken cancellationToken)
    {
        var table = new Dictionary<object?[], IDictionary<string, object?>>(_comparer);
        while (await input.Read(cancellationToken).ConfigureAwait(false) is { } batch)
        {
            held?.Hold(batch);
            foreach (var row in batch.Rows)
            {
                if (!RecordKeyReader.TryRead(row, _referenceKeys, out var key, out var missing))
                {
                    return Failure.From(FlowLog<Graphs.Building.FlowBuildContext>.FieldMissing(_logger, Name, ReferenceName, missing!));
                }

                if (key.Any(value => value is null))
                {
                    continue;
                }

                if (!table.TryAdd(KeyValuesComparer.Normalise(key), row))
                {
                    return Failure.From(FlowLog<Graphs.Building.FlowBuildContext>.DuplicateReferenceKey(_logger, Name, string.Join(", ", key)));
                }
            }
        }

        return Result<Dictionary<object?[], IDictionary<string, object?>>>.Succeeded(table);
    }

    [ReturnsResultCodes(20907, 20914, 20916)]
    private async Task<Result> Stream(
        FlowInputPump main,
        Dictionary<object?[], IDictionary<string, object?>> table,
        FlowBatchWriter matched,
        FlowBatchWriter? unmatched,
        CancellationToken cancellationToken)
    {
        await foreach (var batch in main.ReadAll(cancellationToken).ConfigureAwait(false))
        {
            foreach (var row in batch.Rows)
            {
                var sent = await SendRow(row, table, matched, unmatched, cancellationToken).ConfigureAwait(false);
                if (!sent.IsSuccess)
                {
                    return sent;
                }
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodes(20907, 20914, 20916)]
    private async Task<Result> SendRow(
        IDictionary<string, object?> row,
        Dictionary<object?[], IDictionary<string, object?>> table,
        FlowBatchWriter matched,
        FlowBatchWriter? unmatched,
        CancellationToken cancellationToken)
    {
        if (!RecordKeyReader.TryRead(row, _keys, out var key, out var missing))
        {
            return Failure.From(FlowLog<Graphs.Building.FlowBuildContext>.FieldMissing(_logger, Name, InputName, missing!));
        }

        if (key.Any(value => value is null) || !table.TryGetValue(KeyValuesComparer.Normalise(key), out var reference))
        {
            if (unmatched is null)
            {
                return Failure.From(FlowLog<Graphs.Building.FlowBuildContext>.LookupNoMatch(_logger, Name, string.Join(", ", key)));
            }

            await unmatched.Add(row, cancellationToken).ConfigureAwait(false);
            return Result.Succeeded();
        }

        var built = new Dictionary<string, object?>(row, StringComparer.OrdinalIgnoreCase);
        foreach (var map in _bring)
        {
            if (built.ContainsKey(map.Target))
            {
                return Failure.From(FlowLog<Graphs.Building.FlowBuildContext>.FieldCollision(_logger, Name, map.Target));
            }

            if (!reference.TryGetValue(map.Source!, out var value))
            {
                return Failure.From(FlowLog<Graphs.Building.FlowBuildContext>.FieldMissing(_logger, Name, ReferenceName, map.Source!));
            }

            built[map.Target] = value;
        }

        await matched.Add(built, cancellationToken).ConfigureAwait(false);
        return Result.Succeeded();
    }
}
