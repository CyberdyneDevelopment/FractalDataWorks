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
/// Matches the output rows on the key columns: inserts new keys and updates a matched row when a compare column differs,
/// keeping history when versioning is stated. A soft delete of the keys absent from the rows follows as a second command.
/// </summary>
[TypeOption(typeof(LoadStepCommandBuilders), "Upsert")]
public sealed class UpsertLoadStepCommandBuilder : LoadStepCommandBuilderBase
{
    private const string LoadKind = "Upsert";

    /// <summary>Initializes a new instance of the <see cref="UpsertLoadStepCommandBuilder"/> class.</summary>
    public UpsertLoadStepCommandBuilder() : base(LoadKind)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Result<IReadOnlyList<IDataCommand>> Build(LoadCommandInput input)
    {
        var options = Options(input);
        if (!options.HasSucceeded(out var optionsValue))
            return options.PassUp<IReadOnlyList<IDataCommand>>();

        var soft = SoftDeleteAbsent(input);
        if (!soft.HasSucceeded(out var softValue))
            return soft.PassUp<IReadOnlyList<IDataCommand>>();
        if (input.Rows.Count == 0 && softValue is not null)
            return Failure.From(PipelineRunLog<PipelineLoadExecutor>.AbsentSetEmpty(input.Logger, input.Owner));
        if (input.Rows.Count == 0)
            return Built();

        var shaped = LoadRows.Shape(input.Owner, input.Rows, optionsValue!.WriteColumns, [], input.Logger);
        if (!shaped.HasSucceeded(out var shapedValue))
            return shaped.PassUp<IReadOnlyList<IDataCommand>>();

        var commands = new List<IDataCommand> { new BulkUpsertCommand<IDictionary<string, object?>>(shapedValue!, optionsValue) };
        if (softValue is not null)
            commands.Add(softValue);
        return Built(commands);
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<Fdw.Commands.Data.Upserts.UpsertOptions> Options(LoadCommandInput input)
    {
        var bindings = ValueBindings.Build(input.Row.ValueSources, input.Owner, input.Logger);
        if (!bindings.HasSucceeded(out var bindingsValue))
            return bindings.PassUp<Fdw.Commands.Data.Upserts.UpsertOptions>();

        var options = new Fdw.Commands.Data.Upserts.UpsertOptions(LoadColumns.Keys(input.Row), LoadColumns.Compares(input.Row), LoadColumns.Writes(input.Row))
        {
            Versioning = LoadVersioning.For(input.Row),
            ValueSources = bindingsValue!.Count == 0 ? null : bindingsValue,
        };
        // The command layer's own coded message is the cause, passed up whole; the load's message after it says where (FDW-6952).
        var problem = options.FirstProblem();
        return problem is null
            ? Result<Fdw.Commands.Data.Upserts.UpsertOptions>.Succeeded(options)
            : Failure.From(problem).Caused(PipelineRunLog<PipelineLoadExecutor>.LoadOptionsRefused(input.Logger, input.Owner, LoadKind));
    }

    // The command layer's upsert carries no soft delete, so the engine follows it with a delete that flags the keys the
    // rows no longer hold: both run in the load's unit of work.
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<DeleteCommand?> SoftDeleteAbsent(LoadCommandInput input)
    {
        // A load that stages its keys (FDW-4956) builds no delete per batch: the executor appends the batch's keys to the stage and the sweep runs once.
        if (string.IsNullOrWhiteSpace(input.Row.SoftDeleteMode) || input.KeysStaged)
            return Result<DeleteCommand?>.NoValue();

        var keys = LoadColumns.Keys(input.Row);
        var keyRows = LoadRows.Shape(input.Owner, input.Rows, keys, [], input.Logger);
        if (!keyRows.HasSucceeded(out var keyRowsValue))
            return keyRows.PassUp<DeleteCommand?>();

        var absent = new Fdw.Commands.Data.SoftDeletes.AbsentKeySet(
            keys, keyRowsValue!.Select(row => (IReadOnlyDictionary<string, object?>)new ReadOnlyDictionary<string, object?>(row)).ToList());
        var soft = LoadSoftDeletes.Create(input, LoadKind, absentAllowed: true, markerAllowed: false, absent);
        return !soft.HasSucceeded(out var softValue)
            ? soft.PassUp<DeleteCommand?>()
            : Result<DeleteCommand?>.Succeeded(new DeleteCommand { SoftDelete = softValue });
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> RequiredCapabilities(PipelineLoadStepConfiguration row) => WithSoftDelete(row);
}
