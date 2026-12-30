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
/// A merge join: pairs the rows of two inputs on key fields and sends each pair out as one row (FDW-1386). SSIS Merge Join,
/// done as a hash join: neither input has to be sorted.
/// </summary>
/// <remarks>
/// <para>
/// The right input is built into a hash table by key; the left input then streams past it. The hash table holds the whole right
/// side, so put the smaller input on the right. Which unmatched rows are kept is stated by the <see cref="IJoinKind"/>.
/// </para>
/// <para>
/// A row whose key has a null never matches (as in SQL) but is kept or dropped as an unmatched row. The output row has the left
/// fields as they are and the right fields under <c>rightPrefix</c>; a collision between a left field and a prefixed right field
/// fails the run and names the field rather than overwriting one with the other.
/// </para>
/// </remarks>
public sealed class FlowMergeJoin : IFlowComponent
{
    /// <summary>The name of the left input node.</summary>
    public const string LeftName = "left";

    /// <summary>The name of the right input node.</summary>
    public const string RightName = "right";

    /// <summary>The name of the output node.</summary>
    public const string OutputName = "output";

    private readonly List<string> _leftKeys;
    private readonly List<string> _rightKeys;
    private readonly IJoinKind _kind;
    private readonly string _rightPrefix;
    private readonly int _batchSize;
    private readonly KeyValuesComparer _comparer;
    private readonly ILogger<Graphs.Building.FlowBuildContext> _logger;

    /// <summary>Initializes a new instance of the <see cref="FlowMergeJoin"/> class.</summary>
    /// <param name="name">The component's name.</param>
    /// <param name="leftKeys">The key fields of the left rows; at least one.</param>
    /// <param name="rightKeys">The key fields of the right rows, in the same order and number.</param>
    /// <param name="kind">Which unmatched rows are kept.</param>
    /// <param name="rightPrefix">What is put before each right field name in the output row; empty only when no name collides.</param>
    /// <param name="batchSize">How many rows go in an output batch; at least one.</param>
    /// <param name="ignoreCase">Whether key text that differs only in case matches: the server's choice (<c>IInMemoryJoinPolicy</c>, FDW-8053).</param>
    /// <param name="logger">The logger.</param>
    public FlowMergeJoin(
        string name,
        IReadOnlyList<string> leftKeys,
        IReadOnlyList<string> rightKeys,
        IJoinKind kind,
        string rightPrefix,
        int batchSize,
        bool ignoreCase,
        ILogger<Graphs.Building.FlowBuildContext>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (ReferenceEquals(kind, JoinKinds.NotFound))
        {
            throw new ArgumentException("A join states which unmatched rows it keeps.", nameof(kind));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
        if (leftKeys.Count == 0 || leftKeys.Count != rightKeys.Count)
        {
            throw new ArgumentException("A join states at least one key field and the same number on each side.", nameof(leftKeys));
        }

        Name = name;
        _leftKeys = [.. leftKeys];
        _rightKeys = [.. rightKeys];
        _kind = kind;
        _rightPrefix = rightPrefix;
        _batchSize = batchSize;
        _comparer = new KeyValuesComparer(ignoreCase);
        _logger = logger ?? NullLogger<Graphs.Building.FlowBuildContext>.Instance;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> Inputs => [LeftName, RightName];

    /// <inheritdoc />
    public IReadOnlyList<string> Outputs => [OutputName];

    /// <inheritdoc />
    [ReturnsResultCodes(20907, 20914, 90002, 91010)]
    public async Task<Result> Run(IFlowPorts ports, CancellationToken cancellationToken = default)
    {
        // The right side and what the pump takes for the left while it is built are held by the join until it ends (FDW-5231).
        var held = FlowHeld.Of(ports);
        try
        {
            return await Join(ports, held, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            held?.ReleaseAll();
        }
    }

    [ReturnsResultCodes(20907, 20914, 90002, 91010)]
    private async Task<Result> Join(IFlowPorts ports, FlowHeldGauge? held, CancellationToken cancellationToken)
    {
        var left = FlowInputPump.Start(ports.Input(LeftName), held, cancellationToken);
        var built = await BuildRight(ports.Input(RightName), held, cancellationToken).ConfigureAwait(false);
        if (!built.HasSucceeded(out var builtValue))
        {
            return built.PassUp();
        }

        var output = new FlowBatchWriter(ports.Output(OutputName), _batchSize);
        var leftFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var joined = await Probe(left, builtValue!, leftFields, output, cancellationToken).ConfigureAwait(false);
        await left.Completion.ConfigureAwait(false);
        if (!joined.IsSuccess)
        {
            return joined;
        }

        var tail = await UnmatchedRight(builtValue!, leftFields, output, cancellationToken).ConfigureAwait(false);
        return !tail.IsSuccess ? tail : await output.Flush(cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodes(20907)]
    private async Task<Result<RightSide>> BuildRight(IFlowInput input, FlowHeldGauge? held, CancellationToken cancellationToken)
    {
        var side = new RightSide(_comparer);
        while (await input.Read(cancellationToken).ConfigureAwait(false) is { } batch)
        {
            held?.Hold(batch);
            foreach (var row in batch.Rows)
            {
                foreach (var field in row.Keys)
                {
                    side.Fields.Add(field);
                }

                if (!RecordKeyReader.TryRead(row, _rightKeys, out var key, out var missing))
                {
                    return Failure.From(FlowLog<Graphs.Building.FlowBuildContext>.FieldMissing(_logger, Name, RightName, missing!));
                }

                side.Add(new RightEntry(row), key);
            }
        }

        return Result<RightSide>.Succeeded(side);
    }

    [ReturnsResultCodes(20907, 20914)]
    private async Task<Result> Probe(
        FlowInputPump left, RightSide right, HashSet<string> leftFields, FlowBatchWriter output, CancellationToken cancellationToken)
    {
        await foreach (var batch in left.ReadAll(cancellationToken).ConfigureAwait(false))
        {
            foreach (var row in batch.Rows)
            {
                foreach (var field in row.Keys)
                {
                    leftFields.Add(field);
                }

                var sent = await SendLeft(row, right, output, cancellationToken).ConfigureAwait(false);
                if (!sent.IsSuccess)
                {
                    return sent;
                }
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodes(20907, 20914)]
    private async Task<Result> SendLeft(IDictionary<string, object?> row, RightSide right, FlowBatchWriter output, CancellationToken cancellationToken)
    {
        if (!RecordKeyReader.TryRead(row, _leftKeys, out var key, out var missing))
        {
            return Failure.From(FlowLog<Graphs.Building.FlowBuildContext>.FieldMissing(_logger, Name, LeftName, missing!));
        }

        var partners = right.Find(key);
        if (partners.Count == 0)
        {
            return _kind.KeepsUnmatchedLeft
                ? await EmitPair(row, row.Keys, null, right.Fields, output, cancellationToken).ConfigureAwait(false)
                : Result.Succeeded();
        }

        foreach (var partner in partners)
        {
            partner.Matched = true;
            var emitted = await EmitPair(row, row.Keys, partner.Row, right.Fields, output, cancellationToken).ConfigureAwait(false);
            if (!emitted.IsSuccess)
            {
                return emitted;
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodes(20914)]
    private async Task<Result> UnmatchedRight(RightSide right, HashSet<string> leftFields, FlowBatchWriter output, CancellationToken cancellationToken)
    {
        if (!_kind.KeepsUnmatchedRight)
        {
            return Result.Succeeded();
        }

        foreach (var entry in right.Entries.Where(e => !e.Matched))
        {
            var emitted = await EmitPair(null, leftFields, entry.Row, right.Fields, output, cancellationToken).ConfigureAwait(false);
            if (!emitted.IsSuccess)
            {
                return emitted;
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodes(20914)]
    private async Task<Result> EmitPair(
        IDictionary<string, object?>? left,
        IEnumerable<string> leftNames,
        IDictionary<string, object?>? right,
        HashSet<string> rightNames,
        FlowBatchWriter output,
        CancellationToken cancellationToken)
    {
        var built = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in leftNames)
        {
            built[field] = left is not null && left.TryGetValue(field, out var value) ? value : null;
        }

        foreach (var field in rightNames)
        {
            var target = _rightPrefix + field;
            if (built.ContainsKey(target))
            {
                return Failure.From(FlowLog<Graphs.Building.FlowBuildContext>.FieldCollision(_logger, Name, target));
            }

            built[target] = right is not null && right.TryGetValue(field, out var value) ? value : null;
        }

        await output.Add(built, cancellationToken).ConfigureAwait(false);
        return Result.Succeeded();
    }

    private sealed class RightEntry(IDictionary<string, object?> row)
    {
        public IDictionary<string, object?> Row { get; } = row;

        public bool Matched { get; set; }
    }

    private sealed class RightSide(KeyValuesComparer comparer)
    {
        private readonly Dictionary<object?[], List<RightEntry>> _byKey = new(comparer);

        public HashSet<string> Fields { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<RightEntry> Entries { get; } = [];

        public void Add(RightEntry entry, object?[] key)
        {
            Entries.Add(entry);
            if (key.Any(value => value is null))
            {
                return;
            }

            var normalised = KeyValuesComparer.Normalise(key);
            if (!_byKey.TryGetValue(normalised, out var list))
            {
                list = [];
                _byKey[normalised] = list;
            }

            list.Add(entry);
        }

        public List<RightEntry> Find(object?[] key) =>
            key.Any(value => value is null) || !_byKey.TryGetValue(KeyValuesComparer.Normalise(key), out var list) ? [] : list;
    }
}
