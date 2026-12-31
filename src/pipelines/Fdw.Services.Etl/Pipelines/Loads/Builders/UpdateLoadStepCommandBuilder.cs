using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Etl.Logging;

namespace Fdw.Services.Etl.Pipelines.Loads.Builders;

/// <summary>
/// Updates the write columns of the row each output row matches on the key columns, the whole batch in one set-based bulk update
/// (FDW-4953), optionally flagging marker rows deleted.
/// </summary>
[TypeOption(typeof(LoadStepCommandBuilders), "Update")]
public sealed class UpdateLoadStepCommandBuilder : LoadStepCommandBuilderBase
{
    private const string LoadKind = "Update";

    /// <summary>Initializes a new instance of the <see cref="UpdateLoadStepCommandBuilder"/> class.</summary>
    public UpdateLoadStepCommandBuilder() : base(LoadKind)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<IReadOnlyList<IDataCommand>> Build(LoadCommandInput input)
    {
        if (input.Rows.Count == 0)
            return Built();

        var bindings = ValueBindings.Build(input.Row.ValueSources, input.Owner, input.Logger);
        if (!bindings.HasSucceeded(out var bindingsValue))
            return bindings.PassUp<IReadOnlyList<IDataCommand>>();
        var values = ValueBindings.RowValues(bindingsValue!, input.Owner, LoadKind, replacesRows: true, input.Now, input.Logger);
        if (!values.HasSucceeded(out var valuesValue))
            return values.PassUp<IReadOnlyList<IDataCommand>>();

        var soft = SoftDelete(input);
        if (!soft.HasSucceeded(out var softValue))
            return soft.PassUp<IReadOnlyList<IDataCommand>>();

        // Each row carries its keys and the columns it writes; the batch is one set-based update (FDW-4953).
        var keys = LoadColumns.Keys(input.Row);
        var writes = LoadColumns.Writes(input.Row);
        var shaped = LoadRows.Shape(input.Owner, input.Rows, Staged(keys, writes), valuesValue!, input.Logger);
        if (!shaped.HasSucceeded(out var shapedValue))
            return shaped.PassUp<IReadOnlyList<IDataCommand>>();
        var present = LoadKeyFilters.KeysPresent(input.Owner, keys, shapedValue!, input.Logger);
        if (!present.IsSuccess)
            return present.PassUp<IReadOnlyList<IDataCommand>>();

        var options = new Fdw.Commands.Data.Updates.BulkUpdateOptions(keys, [.. writes, .. valuesValue!.Select(value => value.Key)]);
        // The command layer's own coded message is the cause, passed up whole; the load's message after it says where (FDW-6952).
        var problem = options.FirstProblem();
        if (problem is not null)
            return Failure.From(problem).Caused(PipelineRunLog<PipelineLoadExecutor>.LoadOptionsRefused(input.Logger, input.Owner, LoadKind));

        return Built(new BulkUpdateCommand<IDictionary<string, object?>>(shapedValue!, options) { SoftDelete = softValue, UnmatchedKeySample = input.UnmatchedKeySample });
    }

    // The key columns, then the write columns that are not keys: a write column that is also a key is matched on, never set.
    private static List<string> Staged(IReadOnlyList<string> keys, IReadOnlyList<string> writes)
        => [.. keys, .. writes.Where(write => !keys.Contains(write, StringComparer.OrdinalIgnoreCase))];

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<Fdw.Commands.Data.SoftDeletes.SoftDeleteOptions?> SoftDelete(LoadCommandInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Row.SoftDeleteMode))
            return Result<Fdw.Commands.Data.SoftDeletes.SoftDeleteOptions?>.NoValue();
        var soft = LoadSoftDeletes.Create(input, LoadKind, absentAllowed: false, markerAllowed: true, absent: null);
        return !soft.HasSucceeded(out var softValue)
            ? soft.PassUp<Fdw.Commands.Data.SoftDeletes.SoftDeleteOptions?>()
            : softValue is null ? Result<Fdw.Commands.Data.SoftDeletes.SoftDeleteOptions?>.NoValue() : Result<Fdw.Commands.Data.SoftDeletes.SoftDeleteOptions?>.Succeeded(softValue);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> RequiredCapabilities(PipelineLoadStepConfiguration row) => WithSoftDelete(row);
}
