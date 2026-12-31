using System;
using System.Collections.Generic;
using System.Globalization;
using Fdw.Commands.Data.Logging;
using Fdw.Commands.Data.SoftDeletes;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Pipelines.Loads;

/// <summary>
/// Checks the options one load row states (FDW-1108): its column lists, its versioning, its soft delete and its value sources, and
/// refuses what is incomplete or contradicts itself, with a reason, before anything is saved or run.
/// </summary>
/// <remarks>
/// <para>
/// The rules each load kind carries are flags on its option (<see cref="ILoadOptionShape"/>), so one check validates the options of any kind and
/// never branches on a name. It checks only what the row says about itself: known names, option pairs that are stated together, and the options
/// the kind needs. It never fills a missing option in: a missing one is a refusal. Whether the columns exist in the data sets is for the API,
/// which validates against the data set schemas.
/// </para>
/// <para>
/// Why a static class: it holds no state, and the graph's destination components and the engine call the same code, so they cannot disagree
/// about what a valid load row is. The checks of a whole stage-list pipeline's load (its mode, its steps, its reject steps, its run parameters)
/// went with that pipeline (FDW-1591).
/// </para>
/// </remarks>
public static class PipelineLoadValidator
{

    [ReturnsResultCodeRange(20015, 20020)]
    internal static Result ValidateColumnLists<TOwner>(
        string owner,
        PipelineLoadStepConfiguration row,
        ILoadOptionShape shape,
        string shapeName,
        ILogger<TOwner> logger)
    {
        var columns = ValidateColumns(owner, row.Columns, forValueSource: false, logger);
        if (!columns.IsSuccess)
            return columns;

        var keys = 0;
        var compares = 0;
        var writes = 0;
        foreach (var column in row.Columns)
        {
            var role = PipelineLoadColumnRoles.ByName(column.Role);
            keys += role.IsMatchKey ? 1 : 0;
            compares += role.IsComparison ? 1 : 0;
            writes += role.IsWritten ? 1 : 0;
        }

        var key = CheckOption(owner, "key columns", keys > 0, shape.UsesKeyColumns, shape.UsesKeyColumns, shapeName, logger);
        if (!key.IsSuccess)
            return key;
        var compare = CheckOption(owner, "compare columns", compares > 0, required: false, allowed: shape.UsesCompareColumns, shapeName, logger);
        return !compare.IsSuccess
            ? compare
            : CheckOption(owner, "write columns", writes > 0, shape.UsesWriteColumns, shape.UsesWriteColumns, shapeName, logger);
    }

    [ReturnsResultCodeRange(20015, 20016)]
    private static Result CheckOption<TOwner>(
        string owner,
        string option,
        bool present,
        bool required,
        bool allowed,
        string shapeName,
        ILogger<TOwner> logger)
    {
        if (!present)
        {
            return required
                ? Failure.From(PipelineLoadLog<TOwner>.LoadStepOptionMissing(logger, owner, option))
                : Result.Succeeded();
        }

        return allowed
            ? Result.Succeeded()
            : Failure.From(PipelineLoadLog<TOwner>.LoadStepOptionNotApplicable(logger, owner, option, shapeName));
    }

    [ReturnsResultCodes(20016, 20021)]
    internal static Result ValidateVersioning<TOwner>(
        string owner,
        PipelineLoadStepConfiguration row,
        ILoadOptionShape shape,
        string shapeName,
        ILogger<TOwner> logger)
    {
        var hasAny = Has(row.EffectiveFromColumn)
            || Has(row.EffectiveToColumn)
            || Has(row.CurrentFlagColumn)
            || Has(row.InsertOnlyRuleColumn)
            || Has(row.InsertOnlyRuleValue);
        if (!hasAny)
            return Result.Succeeded();
        if (!shape.AllowsVersioning)
            return Failure.From(PipelineLoadLog<TOwner>.LoadStepOptionNotApplicable(logger, owner, "versioning", shapeName));

        var ends = ValidatePair(
            owner, "versioning", nameof(row.EffectiveFromColumn), row.EffectiveFromColumn, nameof(row.EffectiveToColumn), row.EffectiveToColumn, logger);
        if (!ends.IsSuccess)
            return ends;
        var rule = ValidatePair(
            owner, "an insert-only rule", nameof(row.InsertOnlyRuleColumn), row.InsertOnlyRuleColumn, nameof(row.InsertOnlyRuleValue), row.InsertOnlyRuleValue, logger);
        if (!rule.IsSuccess)
            return rule;
        return Has(row.EffectiveFromColumn)
            ? Result.Succeeded()
            : Failure.From(PipelineLoadLog<TOwner>.LoadOptionPairIncomplete(
                logger, owner, "a current-flag column or an insert-only rule", nameof(row.EffectiveFromColumn)));
    }

    [ReturnsResultCodes(20021)]
    private static Result ValidatePair<TOwner>(
        string owner,
        string option,
        string firstName,
        string? first,
        string secondName,
        string? second,
        ILogger<TOwner> logger)
    {
        var hasFirst = Has(first);
        if (hasFirst == Has(second))
            return Result.Succeeded();
        return Failure.From(PipelineLoadLog<TOwner>.LoadOptionPairIncomplete(logger, owner, option, hasFirst ? secondName : firstName));
    }

    // Whether the row states any soft-delete option: the mode, its flag, time and marker columns, or a stage (FDW-4956). One stated without its mode is refused.
    private static bool StatesAnySoftDeleteOption(PipelineLoadStepConfiguration row) =>
        Has(row.SoftDeleteMode)
        || Has(row.DeletedFlagColumn)
        || row.DeletedFlagValue is not null
        || Has(row.DeletedAtColumn)
        || Has(row.SoftDeleteMarkerColumn)
        || Has(row.SoftDeleteMarkerValue)
        || Has(row.StageContainer)
        || Has(row.StageKeyColumn)
        || Has(row.SweepRejectedRowsRule);

    // FDW-7335: each reason answers its own code. Where FDW-6952 gave the command layer's soft-delete options a code for the same reason
    // (CMDDATA-22080, 22083, 22095), that message is the answer, whole; 20023 stays listed so the list is never narrowed.
    [ReturnsResultCodes(20016, 22080, 22083, 22095)]
    [ReturnsResultCodeRange(20021, 20023)]
    [ReturnsResultCodeRange(20037, 20039)]
    internal static Result ValidateSoftDelete<TOwner>(
        string owner,
        PipelineLoadStepConfiguration row,
        ILoadOptionShape shape,
        string shapeName,
        ILogger<TOwner> logger)
    {
        var hasMode = Has(row.SoftDeleteMode);
        if (!StatesAnySoftDeleteOption(row))
            return Result.Succeeded();
        if (!shape.AllowsSoftDelete)
            return Failure.From(PipelineLoadLog<TOwner>.LoadStepOptionNotApplicable(logger, owner, "a soft delete", shapeName));
        if (!hasMode)
            return Failure.From(PipelineLoadLog<TOwner>.SoftDeleteModeMissing(logger, owner));

        var mode = SoftDeleteModes.ByName(row.SoftDeleteMode!);
        if (ReferenceEquals(mode, SoftDeleteModes.NotFound))
            return Failure.From(PipelineLoadLog<TOwner>.SoftDeleteModeUnknown(logger, owner, row.SoftDeleteMode!));
        if (!Has(row.DeletedFlagColumn))
            return Failure.From(SoftDeleteOptionsLog<TOwner>.FlagColumnUnnamed(logger));
        if (row.DeletedFlagValue is null)
            return Failure.From(PipelineLoadLog<TOwner>.DeletedFlagValueMissing(logger, owner));

        var marker = ValidatePair(
            owner, "a soft delete marker", nameof(row.SoftDeleteMarkerColumn), row.SoftDeleteMarkerColumn, nameof(row.SoftDeleteMarkerValue), row.SoftDeleteMarkerValue, logger);
        if (!marker.IsSuccess)
            return marker;
        if (ReferenceEquals(mode, SoftDeleteModes.AbsentFromStage))
            return Failure.From(PipelineLoadLog<TOwner>.AbsentFromStageStated(logger, owner));
        return ValidateMarkerUse(row, mode, logger);
    }

    /// <summary>
    /// Checks the unmatched keys rule of a load (FDW-4988). A load whose kind writes existing rows by key (an update, a delete by key) states what a key that
    /// matched no row does, Fail or Warn; any other load, and an absent-from-source delete, which matches nothing by key, takes none.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="owner">What the load is, for messages.</param>
    /// <param name="row">The load row.</param>
    /// <param name="kind">The load kind.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Success, or the refusal that names what is wrong.</returns>
    [ReturnsResultCodes(20016)]
    [ReturnsResultCodeRange(20035, 20036)]
    internal static Result ValidateUnmatchedKeys<TOwner>(string owner, PipelineLoadStepConfiguration row, ILoadStepKind kind, ILogger<TOwner> logger)
    {
        if (!MatchesByKey(row, kind))
        {
            return Has(row.UnmatchedKeysRule)
                ? Failure.From(PipelineLoadLog<TOwner>.LoadStepOptionNotApplicable(logger, owner, "an unmatched keys rule", kind.Name))
                : Result.Succeeded();
        }

        if (!Has(row.UnmatchedKeysRule))
            return Failure.From(PipelineLoadLog<TOwner>.UnmatchedKeysRuleMissing(logger, owner, kind.Name));
        return ReferenceEquals(UnmatchedKeysRules.ByName(row.UnmatchedKeysRule!), UnmatchedKeysRules.NotFound)
            ? Failure.From(PipelineLoadLog<TOwner>.UnmatchedKeysRuleUnknown(logger, owner, row.UnmatchedKeysRule!))
            : Result.Succeeded();
    }

    /// <summary>Whether a load finds existing rows by their keys, so a key can match no row (FDW-4988): its kind does, and it is not an absent-from-source delete.</summary>
    /// <param name="row">The load row.</param>
    /// <param name="kind">The load kind.</param>
    /// <returns><see langword="true"/> when the load can miss a key.</returns>
    internal static bool MatchesByKey(PipelineLoadStepConfiguration row, ILoadStepKind kind) =>
        kind.WritesExistingRowsByKey
        && !(Has(row.SoftDeleteMode) && ReferenceEquals(SoftDeleteModes.ByName(row.SoftDeleteMode!), SoftDeleteModes.AbsentFromSource));

    /// <summary>
    /// Checks the stage of a load (FDW-4956). A graph destination that writes a database with an AbsentFromSource soft delete stages each batch's keys in a
    /// container it names and sweeps once at the end, so it holds no rows: its stage container, stage key column and rejected-rows rule are each required.
    /// Every other load (another mode, a file destination, a load step given its rows whole) stages nothing and takes none of them.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="owner">What the load is, for messages.</param>
    /// <param name="row">The load row.</param>
    /// <param name="stagesKeys">Whether the load stages its keys.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Success, or the refusal that names what is wrong.</returns>
    [ReturnsResultCodes(20023, 20034)]
    [ReturnsResultCodeRange(20040, 20043)]
    internal static Result ValidateStage<TOwner>(string owner, PipelineLoadStepConfiguration row, bool stagesKeys, ILogger<TOwner> logger)
    {
        if (!stagesKeys)
        {
            return Has(row.StageContainer) || Has(row.StageKeyColumn) || Has(row.SweepRejectedRowsRule)
                ? Failure.From(PipelineLoadLog<TOwner>.StageNotTaken(logger, owner))
                : Result.Succeeded();
        }

        if (!Has(row.StageContainer))
            return Failure.From(PipelineLoadLog<TOwner>.StageContainerMissing(logger, owner));
        if (!Has(row.StageKeyColumn))
            return Failure.From(PipelineLoadLog<TOwner>.StageKeyColumnMissing(logger, owner));
        if (!Has(row.SweepRejectedRowsRule))
            return Failure.From(PipelineLoadLog<TOwner>.SweepRejectedRowsRuleMissing(logger, owner));
        return ReferenceEquals(SweepRejectedRowsRules.ByName(row.SweepRejectedRowsRule!), SweepRejectedRowsRules.NotFound)
            ? Failure.From(PipelineLoadLog<TOwner>.SweepRejectedRowsRuleUnknown(logger, owner, row.SweepRejectedRowsRule!))
            : Result.Succeeded();
    }

    // FDW-7335: a marker the mode needs and does not get, or gets and does not take, is the reason FDW-6952 coded for the command layer's
    // options (CMDDATA-22095, 22083), so that message is the answer. The marker pair is checked first, so a missing marker here is a missing pair.
    [ReturnsResultCodes(20023, 22083, 22095)]
    private static Result ValidateMarkerUse<TOwner>(PipelineLoadStepConfiguration row, ISoftDeleteMode mode, ILogger<TOwner> logger)
    {
        var hasMarker = Has(row.SoftDeleteMarkerColumn);
        if (mode.RequiresMarker && !hasMarker)
            return Failure.From(SoftDeleteOptionsLog<TOwner>.MarkerIncomplete(logger));
        if (!mode.RequiresMarker && hasMarker)
            return Failure.From(SoftDeleteOptionsLog<TOwner>.MarkerNotTaken(logger, mode.Name));
        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20017, 20020)]
    private static Result ValidateColumns<TOwner>(
        string owner,
        IList<PipelineLoadColumnConfiguration> columns,
        bool forValueSource,
        ILogger<TOwner> logger)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            var role = PipelineLoadColumnRoles.ByName(column.Role);
            if (ReferenceEquals(role, PipelineLoadColumnRoles.NotFound))
                return Failure.From(PipelineLoadLog<TOwner>.LoadColumnRoleUnknown(logger, owner, column.Role));
            if (role.BelongsToValueSource != forValueSource)
                return Failure.From(PipelineLoadLog<TOwner>.LoadColumnRoleNotForOwner(
                    logger, owner, column.Role, forValueSource ? "only sequence ordering columns belong to a value source" : "sequence ordering columns belong to a value source"));
            if (string.IsNullOrWhiteSpace(column.ColumnName))
                return Failure.From(PipelineLoadLog<TOwner>.LoadColumnNameBlank(logger, owner, column.Role));
            if (!seen.Add(string.Concat(column.Role, ":", column.Ordinal.ToString(CultureInfo.InvariantCulture))))
                return Failure.From(PipelineLoadLog<TOwner>.LoadColumnOrdinalDuplicated(logger, owner, column.Role, column.Ordinal));
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20017, 20020)]
    [ReturnsResultCodeRange(20024, 20026)]
    [ReturnsResultCodeRange(20030, 20031)]
    internal static Result ValidateValueSources<TOwner>(
        string owner,
        PipelineLoadStepConfiguration row,
        ILogger<TOwner> logger)
    {
        var columnsSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in row.ValueSources)
        {
            var result = ValidateValueSource(owner, source, logger);
            if (!result.IsSuccess)
                return result;
            if (!columnsSeen.Add(source.ColumnName))
                return Failure.From(PipelineLoadLog<TOwner>.ValueSourceColumnDuplicated(logger, owner, source.ColumnName));
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodes(20030)]
    [ReturnsResultCodeRange(20017, 20020)]
    [ReturnsResultCodeRange(20024, 20026)]
    private static Result ValidateValueSource<TOwner>(
        string owner,
        PipelineLoadValueSourceConfiguration source,
        ILogger<TOwner> logger)
    {
        if (string.IsNullOrWhiteSpace(source.ColumnName))
            return Failure.From(PipelineLoadLog<TOwner>.ValueSourceOptionMissing(logger, owner, source.Name, "the target column name"));

        var kind = ValueSourceKinds.ByName(source.SourceKind);
        if (ReferenceEquals(kind, ValueSourceKinds.NotFound))
            return Failure.From(PipelineLoadLog<TOwner>.ValueSourceKindUnknown(logger, owner, source.ColumnName, source.SourceKind));

        var sequence = ValidateValueSourceSequence(owner, source, kind, logger);
        return !sequence.IsSuccess ? sequence : ValidateValueSourceConstant(owner, source, kind, logger);
    }

    [ReturnsResultCodeRange(20025, 20026)]
    private static Result CheckValueSourceOption<TOwner>(
        string owner,
        PipelineLoadValueSourceConfiguration source,
        string option,
        bool present,
        bool required,
        bool allowed,
        IValueSourceKind kind,
        ILogger<TOwner> logger)
    {
        if (present && !allowed)
            return Failure.From(PipelineLoadLog<TOwner>.ValueSourceOptionNotApplicable(logger, owner, source.ColumnName, option, kind.Name));
        return !present && required
            ? Failure.From(PipelineLoadLog<TOwner>.ValueSourceOptionMissing(logger, owner, source.ColumnName, option))
            : Result.Succeeded();
    }

    [ReturnsResultCodeRange(20017, 20020)]
    [ReturnsResultCodeRange(20025, 20026)]
    private static Result ValidateValueSourceSequence<TOwner>(
        string owner,
        PipelineLoadValueSourceConfiguration source,
        IValueSourceKind kind,
        ILogger<TOwner> logger)
    {
        var name = CheckValueSourceOption(owner, source, "a sequence name", Has(source.SequenceName), kind.RequiresSequenceName, kind.RequiresSequenceName, kind, logger);
        if (!name.IsSuccess)
            return name;
        var schema = CheckValueSourceOption(owner, source, "a sequence schema", Has(source.SequenceSchema), required: false, allowed: kind.RequiresSequenceName, kind: kind, logger: logger);
        if (!schema.IsSuccess)
            return schema;
        var database = CheckValueSourceOption(owner, source, "a sequence database", Has(source.SequenceDatabase), required: false, allowed: kind.RequiresSequenceName, kind: kind, logger: logger);
        if (!database.IsSuccess)
            return database;
        var order = CheckValueSourceOption(owner, source, "sequence ordering columns", source.SequenceOrderColumns.Count > 0, kind.RequiresSequenceOrder, kind.RequiresSequenceOrder, kind, logger);
        return !order.IsSuccess ? order : ValidateColumns(source.ColumnName, source.SequenceOrderColumns, forValueSource: true, logger);
    }

    [ReturnsResultCodes(20030)]
    [ReturnsResultCodeRange(20025, 20026)]
    private static Result ValidateValueSourceConstant<TOwner>(
        string owner,
        PipelineLoadValueSourceConfiguration source,
        IValueSourceKind kind,
        ILogger<TOwner> logger)
    {
        var hasValue = source.ConstantValue is not null;
        var hasType = Has(source.ConstantDataType);
        if (!kind.RequiresConstant)
        {
            return hasValue || hasType
                ? Failure.From(PipelineLoadLog<TOwner>.ValueSourceOptionNotApplicable(logger, owner, source.ColumnName, "a constant", kind.Name))
                : Result.Succeeded();
        }

        if (!hasValue || !hasType)
            return Failure.From(PipelineLoadLog<TOwner>.ValueSourceOptionMissing(logger, owner, source.ColumnName, "a constant value and the type that reads it"));
        return ReferenceEquals(DataTypes.ByName(source.ConstantDataType!), DataTypes.NotFound)
            ? Failure.From(PipelineLoadLog<TOwner>.ValueSourceConstantTypeUnknown(logger, owner, source.ColumnName, source.ConstantDataType!))
            : Result.Succeeded();
    }

    private static bool Has(string? value) => !string.IsNullOrWhiteSpace(value);
}
