using Fdw.Data;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Commands.Data.SoftDeletes;
using Fdw.Services.Etl.Abstractions.OptionTypes;

namespace Fdw.Services.Etl.Pipelines.Loads;

/// <summary>
/// One load step, or the load of a graph destination (FDW-1108). The graph destination builders make these rows in memory
/// from the component's settings; nothing reads one from a table.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="StepOrder"/> of <see langword="null"/> is the pipeline's own load: its destination is the pipeline's
/// destination and its kind is the pipeline's <c>LoadMode</c>, so every step-only field is <see langword="null"/>
/// and the row carries only the load options and the value sources. It exists only when the pipeline has no load
/// steps. A step order of 1 or more is a real step, which names its <see cref="Kind"/>, its
/// <see cref="DestinationDataSet"/> and its <see cref="Name"/>. A step's <see cref="Phase"/> says whether it loads the output
/// rows or, as a reject step, the rejected records; load steps and reject steps are each ordered from 1.
/// </para>
/// <para>
/// Every option is <see langword="null"/> until someone states it; nothing here has a default, and the engine
/// refuses a command whose required option is <see langword="null"/>.
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage]
public sealed class PipelineLoadStepConfiguration
{
    /// <summary>
    /// The name the row of the pipeline's own load is stored under.
    /// </summary>
    public const string PipelineLoadName = "PipelineLoad";

    /// <summary>
    /// Gets or sets the unique identifier.
    /// </summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>
    /// Gets or sets the step name, unique within the pipeline; <see cref="PipelineLoadName"/> on the pipeline's own load.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the 1-based position of the step, or <see langword="null"/> on the pipeline's own load.
    /// </summary>
    public int? StepOrder { get; set; }

    /// <summary>
    /// Gets or sets when in a run the row is written and what it writes, resolved against <see cref="LoadPhases"/>: Load for the
    /// pipeline's own load and its load steps, Reject for a reject step, which writes the records the pipeline's stages rejected
    /// (FDW-1142). Always stated: nothing defaults it, and a row that names none is refused.
    /// </summary>
    [ValuesFrom(typeof(LoadPhases))]
    public string Phase { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets what the step does, resolved against <see cref="LoadStepKinds"/>. Required on a step; <see langword="null"/> on the pipeline's own load.
    /// </summary>
    [ValuesFrom(typeof(LoadStepKinds))]
    public string? Kind { get; set; }

    /// <summary>
    /// Gets or sets the data set the step writes to. Required on a step; <see langword="null"/> on the pipeline's own load.
    /// </summary>
    public string? DestinationDataSet { get; set; }

    /// <summary>
    /// Gets or sets the data set a step reads from (same connection as the destination), or <see langword="null"/>. No load step kind reads from a source data set.
    /// </summary>
    public string? SourceDataSet { get; set; }

    /// <summary>
    /// Gets or sets the filter expression a step reads its source rows with, or <see langword="null"/>. No load step kind reads from a source data set.
    /// </summary>
    public string? FilterExpression { get; set; }

    /// <summary>
    /// Gets or sets the column that holds when a row version starts to be current (versioned upsert). Stated together with <see cref="EffectiveToColumn"/>.
    /// </summary>
    public string? EffectiveFromColumn { get; set; }

    /// <summary>
    /// Gets or sets the column that holds when a row version stops being current (versioned upsert). Stated together with <see cref="EffectiveFromColumn"/>.
    /// </summary>
    public string? EffectiveToColumn { get; set; }

    /// <summary>
    /// Gets or sets the optional column that flags the current version of a row (versioned upsert).
    /// </summary>
    public string? CurrentFlagColumn { get; set; }

    /// <summary>
    /// Gets or sets the column whose value marks a row as insert-only: such a row is never modified. Stated together with <see cref="InsertOnlyRuleValue"/>, and only with versioning.
    /// </summary>
    public string? InsertOnlyRuleColumn { get; set; }

    /// <summary>
    /// Gets or sets the value that marks a row as insert-only. Stated together with <see cref="InsertOnlyRuleColumn"/>.
    /// </summary>
    public string? InsertOnlyRuleValue { get; set; }

    /// <summary>
    /// Gets or sets what makes a row soft deleted, resolved against <see cref="SoftDeleteModes"/>, or <see langword="null"/> for a hard delete.
    /// </summary>
    [ValuesFrom(typeof(SoftDeleteModes))]
    public string? SoftDeleteMode { get; set; }

    /// <summary>
    /// Gets or sets the deleted-flag column a soft delete sets instead of removing the row.
    /// </summary>
    public string? DeletedFlagColumn { get; set; }

    /// <summary>
    /// Gets or sets the value a soft delete writes to <see cref="DeletedFlagColumn"/> (FDW-3823). Required with a soft delete.
    /// </summary>
    public bool? DeletedFlagValue { get; set; }

    /// <summary>
    /// Gets or sets the optional column a soft delete stamps with the time of the delete.
    /// </summary>
    public string? DeletedAtColumn { get; set; }

    /// <summary>
    /// Gets or sets the marker column of the <c>MarkerMatches</c> mode.
    /// </summary>
    public string? SoftDeleteMarkerColumn { get; set; }

    /// <summary>
    /// Gets or sets the marker value of the <c>MarkerMatches</c> mode.
    /// </summary>
    public string? SoftDeleteMarkerValue { get; set; }

    /// <summary>
    /// Gets or sets the container the <c>AbsentFromSource</c> mode stages each batch's keys in (FDW-4956), in the target's data store.
    /// </summary>
    public string? StageContainer { get; set; }

    /// <summary>
    /// Gets or sets the column of <see cref="StageContainer"/> that tells this load's run apart (FDW-4956).
    /// </summary>
    public string? StageKeyColumn { get; set; }

    /// <summary>
    /// Gets or sets what the <c>AbsentFromSource</c> sweep does when rows were rejected upstream, resolved against <see cref="SweepRejectedRowsRules"/> (FDW-4956).
    /// </summary>
    [ValuesFrom(typeof(SweepRejectedRowsRules))]
    public string? SweepRejectedRowsRule { get; set; }

    /// <summary>
    /// Gets or sets what a load that writes existing rows by key does with a key that matched no row, resolved against <see cref="UnmatchedKeysRules"/> (FDW-4988).
    /// </summary>
    [ValuesFrom(typeof(UnmatchedKeysRules))]
    public string? UnmatchedKeysRule { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the step is enabled.
    /// </summary>
    public bool IsEnabled { get; set; }

    /// <summary>
    /// Gets or sets the key, compare and write column lists, each ordered by role and ordinal..
    /// </summary>
    [NotStored]
    public IList<PipelineLoadColumnConfiguration> Columns { get; set; } = [];

    /// <summary>
    /// Gets or sets the value sources of the step (the parameters, on an Execute step).
    /// </summary>
    [NotStored]
    public IList<PipelineLoadValueSourceConfiguration> ValueSources { get; set; } = [];
}
