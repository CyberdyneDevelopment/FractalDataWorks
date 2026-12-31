using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Etl.Logging;

namespace Fdw.Services.Etl.Pipelines.Loads.Builders;

/// <summary>
/// Deletes the rows the output rows match on the key columns, the whole batch in one set-based bulk delete (FDW-4954), or flags
/// them deleted instead: by marker, or by the keys absent from the output rows as a single set-based command.
/// </summary>
[TypeOption(typeof(LoadStepCommandBuilders), "Delete")]
public sealed class DeleteLoadStepCommandBuilder : LoadStepCommandBuilderBase
{
    private const string LoadKind = "Delete";

    /// <summary>Initializes a new instance of the <see cref="DeleteLoadStepCommandBuilder"/> class.</summary>
    public DeleteLoadStepCommandBuilder() : base(LoadKind)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<IReadOnlyList<IDataCommand>> Build(LoadCommandInput input)
    {
        var keys = LoadColumns.Keys(input.Row);
        var absentMode = IsAbsentMode(input.Row);

        // A load that stages its keys (FDW-4956) deletes nothing per batch: the executor appends the batch's keys to the stage and the sweep runs once.
        if (absentMode && input.KeysStaged)
            return Built();
        if (input.Rows.Count == 0)
            return absentMode
                ? Failure.From(PipelineRunLog<PipelineLoadExecutor>.AbsentSetEmpty(input.Logger, input.Owner))
                : Built();

        var matched = LoadRows.Shape(input.Owner, input.Rows, keys, [], input.Logger);
        if (!matched.HasSucceeded(out var matchedValue))
            return matched.PassUp<IReadOnlyList<IDataCommand>>();

        return absentMode ? Absent(input, keys, matchedValue!) : ByKey(input, keys, matchedValue!);
    }

    private static bool IsAbsentMode(PipelineLoadStepConfiguration row)
        => !string.IsNullOrWhiteSpace(row.SoftDeleteMode)
            && ReferenceEquals(Fdw.Commands.Data.SoftDeletes.SoftDeleteModes.ByName(row.SoftDeleteMode), Fdw.Commands.Data.SoftDeletes.SoftDeleteModes.AbsentFromSource);

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<IReadOnlyList<IDataCommand>> Absent(
        LoadCommandInput input, IReadOnlyList<string> keys, List<IDictionary<string, object?>> keyRows)
    {
        var absent = new Fdw.Commands.Data.SoftDeletes.AbsentKeySet(
            keys, keyRows.Select(row => (IReadOnlyDictionary<string, object?>)new ReadOnlyDictionary<string, object?>(row)).ToList());
        var soft = LoadSoftDeletes.Create(input, LoadKind, absentAllowed: true, markerAllowed: true, absent);
        return !soft.HasSucceeded(out var softValue)
            ? soft.PassUp<IReadOnlyList<IDataCommand>>()
            : Built(new DeleteCommand { SoftDelete = softValue });
    }

    // The whole batch is one set-based delete over its keys (FDW-4954); a soft delete flags the matched rows instead.
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<IReadOnlyList<IDataCommand>> ByKey(
        LoadCommandInput input, IReadOnlyList<string> keys, List<IDictionary<string, object?>> keyRows)
    {
        Fdw.Commands.Data.SoftDeletes.SoftDeleteOptions? options = null;
        if (!string.IsNullOrWhiteSpace(input.Row.SoftDeleteMode))
        {
            var soft = LoadSoftDeletes.Create(input, LoadKind, absentAllowed: true, markerAllowed: true, absent: null);
            if (!soft.HasSucceeded(out var softValue))
                return soft.PassUp<IReadOnlyList<IDataCommand>>();
            options = softValue;
        }

        var present = LoadKeyFilters.KeysPresent(input.Owner, keys, keyRows, input.Logger);
        if (!present.IsSuccess)
            return present.PassUp<IReadOnlyList<IDataCommand>>();

        var bulk = new Fdw.Commands.Data.Deletes.BulkDeleteOptions(keys);
        // The command layer's own coded message is the cause, passed up whole; the load's message after it says where (FDW-6952).
        var problem = bulk.FirstProblem();
        return problem is not null
            ? Failure.From(problem).Caused(PipelineRunLog<PipelineLoadExecutor>.LoadOptionsRefused(input.Logger, input.Owner, LoadKind))
            : Built(new BulkDeleteCommand<IDictionary<string, object?>>(keyRows, bulk) { SoftDelete = options, UnmatchedKeySample = input.UnmatchedKeySample });
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> RequiredCapabilities(PipelineLoadStepConfiguration row) => string.IsNullOrWhiteSpace(row.SoftDeleteMode) ? [] : [CommandCapabilityTypes.SoftDelete.Name];
}
