using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Upserts;
using Fdw.Commands.Data.ValueSources;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql.ValueSources;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Sql;
using Microsoft.Data.SqlClient;
using Fdw.Commands.Data.Logging;
using Fdw.Messages;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.MsSql.Translators;

/// <summary>
/// Builds the set-based T-SQL batch for an upsert or bulk upsert: stage the rows, update (or, with versioning,
/// close) the rows whose compare columns changed, then insert the keys that have no (current) row. Column names are
/// validated and quoted; values are only ever parameters.
/// </summary>
internal sealed class MsSqlUpsertStatement
{
    private readonly UpsertOptions _options;
    private readonly IStorageContainer _container;
    private readonly ISqlDialect _dialect;
    private readonly string _target;
    private readonly string _temp = MsSqlRowStaging.NewTempTableName();

    internal MsSqlUpsertStatement(UpsertOptions options, IStorageContainer container, ISqlDialect dialect, string target)
    {
        _options = options;
        _container = container;
        _dialect = dialect;
        _target = target;
    }

    /// <summary>Describes the first thing wrong with <paramref name="options"/> for <paramref name="container"/>, or returns <see langword="null"/>.</summary>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static IGenericMessage? Problem(UpsertOptions options, IStorageContainer container, ISqlDialect dialect, ILogger<MsSqlUpsertTranslatorBase> logger)
    {
        var general = options.FirstProblem();
        if (general is not null)
            return general;

        var referenced = ReferencedColumns(options);
        var unsafeName = MsSqlLoadColumns.FirstUnsafe(referenced);
        if (unsafeName is not null)
            return UpsertOptionsLog<MsSqlUpsertTranslatorBase>.ColumnNameUnsafe(logger, unsafeName);

        var unknown = MsSqlLoadColumns.FirstUndeclared(container, referenced);
        if (unknown is not null)
            return UpsertOptionsLog<MsSqlUpsertTranslatorBase>.ColumnNotDeclared(logger, container.Name, unknown);

        return StructureProblem(options, container, logger) ?? ValueSourceProblem(options, dialect, logger);
    }

    private static List<string> ReferencedColumns(UpsertOptions options)
    {
        var columns = new List<string>();
        columns.AddRange(options.KeyColumns);
        columns.AddRange(options.CompareColumns);
        columns.AddRange(options.WriteColumns);
        if (options.ValueSources is not null)
            columns.AddRange(options.ValueSources.Select(v => v.Column));
        if (options.Versioning is null)
            return columns;

        columns.Add(options.Versioning.EffectiveFromColumn);
        columns.Add(options.Versioning.EffectiveToColumn);
        if (options.Versioning.CurrentFlagColumn is not null)
            columns.Add(options.Versioning.CurrentFlagColumn);
        if (options.Versioning.InsertOnlyRule is not null)
            columns.Add(options.Versioning.InsertOnlyRule.Column);
        return columns;
    }

    [ReturnsResultCodeRange(22063, 22065)]
    private static IGenericMessage? StructureProblem(UpsertOptions options, IStorageContainer container, ILogger<MsSqlUpsertTranslatorBase> logger)
    {
        var key = options.CompareColumns.FirstOrDefault(c => options.KeyColumns.Contains(c, StringComparer.OrdinalIgnoreCase));
        if (key is not null)
            return UpsertOptionsLog<MsSqlUpsertTranslatorBase>.CompareColumnIsKey(logger, key);

        var unmovable = options.CompareColumns.Concat(options.KeyColumns)
            .FirstOrDefault(c => MsSqlLoadColumns.IsComputed(container, c));
        if (unmovable is not null)
            return UpsertOptionsLog<MsSqlUpsertTranslatorBase>.MatchColumnComputed(logger, unmovable);

        var identityCompare = options.CompareColumns.FirstOrDefault(c => MsSqlLoadColumns.IsIdentity(container, c));
        return identityCompare is null ? null : UpsertOptionsLog<MsSqlUpsertTranslatorBase>.CompareColumnIsIdentity(logger, identityCompare);
    }

    [ReturnsResultCodeRange(22067, 22068)]
    private static IGenericMessage? ValueSourceProblem(UpsertOptions options, ISqlDialect dialect, ILogger<MsSqlUpsertTranslatorBase> logger)
    {
        var context = new MsSqlValueSourceContext(new SqlCommand(), dialect, "s");
        var bindings = new List<ColumnValueBinding>();
        if (options.ValueSources is not null)
            bindings.AddRange(options.ValueSources);

        foreach (var binding in bindings)
        {
            if (Render(binding.Source, context) is null)
                return UpsertOptionsLog<MsSqlUpsertTranslatorBase>.ValueSourceNotRendered(logger, binding.Column);
            if (binding.Source is NextSequenceValueSource sequence
                && sequence.OrderBy.Any(o => !options.WriteColumns.Contains(o, StringComparer.OrdinalIgnoreCase)))
                return UpsertOptionsLog<MsSqlUpsertTranslatorBase>.SequenceOrdersByUnwrittenColumn(logger, binding.Column);
        }

        return null;
    }

    /// <summary>
    /// Builds the write as a set-based batch over <paramref name="rows"/> (FDW-4958): the update or close and the insert, read from the temporary
    /// table, with their parameters added to <paramref name="command"/>; the caller renders it inline or staged.
    /// </summary>
    /// <returns>The batch, or <see langword="null"/> when a value source cannot be rendered.</returns>
    internal MsSqlSetBasedBatch? Batch(SqlCommand command, IReadOnlyList<object> rows)
    {
        var context = new MsSqlValueSourceContext(command, _dialect, "s");
        var versioning = _options.Versioning;
        var insert = Insert(context);
        if (insert is null)
            return null;

        var declarations = versioning is null ? string.Empty : "DECLARE @fdw_now datetimeoffset(7) = SYSDATETIMEOFFSET(); ";
        var change = versioning is null ? Update(command) : Close(command, versioning);
        return new MsSqlSetBasedBatch(
            command,
            _temp,
            _target,
            _dialect,
            SetBasedColumns.Declared(_container, _options.WriteColumns),
            SetBasedColumns.Declared(_container, _options.KeyColumns),
            rows,
            declarations,
            change + insert,
            UseTransaction: true,
            IdentityInsert: _options.WriteColumns.Any(c => MsSqlLoadColumns.IsIdentity(_container, c)));
    }

    private string Update(SqlCommand command)
    {
        var updateColumns = _options.WriteColumns.Where(c =>
            !_options.KeyColumns.Contains(c, StringComparer.OrdinalIgnoreCase)
            && !MsSqlLoadColumns.IsIdentity(_container, c)
            && !MsSqlLoadColumns.IsComputed(_container, c));
        var set = string.Join(", ", updateColumns.Select(c => $"t.{Q(c)} = s.{Q(c)}"));
        if (set.Length == 0)
            return string.Empty;
        return $"UPDATE t SET {set} FROM {_target} AS t WITH (UPDLOCK, HOLDLOCK) INNER JOIN {_temp} AS s ON {KeysOn("t")} "
               + $"WHERE ({Differs()}){MarkerPredicate(command)}; ";
    }

    private string Close(SqlCommand command, VersioningOptions versioning) =>
        $"UPDATE t SET t.{Q(versioning.EffectiveToColumn)} = @fdw_now{ClearFlag(versioning)} FROM {_target} AS t WITH (UPDLOCK, HOLDLOCK) "
        + $"INNER JOIN {_temp} AS s ON {KeysOn("t")} "
        + $"WHERE t.{Q(versioning.EffectiveToColumn)} IS NULL AND ({Differs()}){MarkerPredicate(command)}; ";

    private string? Insert(MsSqlValueSourceContext context)
    {
        var columns = _options.WriteColumns
            .Where(c => !MsSqlLoadColumns.IsIdentity(_container, c) && !MsSqlLoadColumns.IsComputed(_container, c))
            .ToList();
        var targets = columns.Select(Q).ToList();
        var values = columns.Select(c => $"s.{Q(c)}").ToList();

        var bindings = new List<ColumnValueBinding>();
        if (_options.ValueSources is not null)
            bindings.AddRange(_options.ValueSources);
        foreach (var binding in bindings)
        {
            var expression = Render(binding.Source, context);
            if (expression is null)
                return null;
            targets.Add(Q(binding.Column));
            values.Add(expression);
        }

        var versioning = _options.Versioning;
        if (versioning is not null)
        {
            targets.Add(Q(versioning.EffectiveFromColumn));
            values.Add("@fdw_now");
            targets.Add(Q(versioning.EffectiveToColumn));
            values.Add("NULL");
            if (versioning.CurrentFlagColumn is not null)
            {
                targets.Add(Q(versioning.CurrentFlagColumn));
                values.Add("1");
            }
        }

        var currentOnly = versioning is null ? string.Empty : $" AND e.{Q(versioning.EffectiveToColumn)} IS NULL";
        return $"INSERT INTO {_target} ({string.Join(", ", targets)}) SELECT {string.Join(", ", values)} FROM {_temp} AS s "
               + $"WHERE NOT EXISTS (SELECT 1 FROM {_target} AS e WITH (UPDLOCK, HOLDLOCK) WHERE {KeysOn("e")}{currentOnly}); ";
    }

    private string MarkerPredicate(SqlCommand command)
    {
        var marker = _options.Versioning?.InsertOnlyRule;
        if (marker is null)
            return string.Empty;
        command.Parameters.Add(new SqlParameter("@fdw_marker", marker.Value));
        return $" AND (t.{Q(marker.Column)} IS NULL OR t.{Q(marker.Column)} <> @fdw_marker)";
    }

    private string KeysOn(string targetAlias) =>
        string.Join(" AND ", _options.KeyColumns.Select(k => $"{targetAlias}.{Q(k)} = s.{Q(k)}"));

    private string ClearFlag(VersioningOptions versioning) =>
        versioning.CurrentFlagColumn is null ? string.Empty : $", t.{Q(versioning.CurrentFlagColumn)} = 0";

    private string Differs() =>
        _options.CompareColumns.Count == 0
            ? "1 = 1"
            : string.Join(" OR ", _options.CompareColumns.Select(c =>
                $"(t.{Q(c)} <> s.{Q(c)} OR (t.{Q(c)} IS NULL AND s.{Q(c)} IS NOT NULL) OR (t.{Q(c)} IS NOT NULL AND s.{Q(c)} IS NULL))"));

    private string Q(string name) => _dialect.QuoteIdentifier(name);

    private static string? Render(ColumnValueSource source, MsSqlValueSourceContext context) =>
        MsSqlValueSourceRenderers.ByName(source.Kind).Render(source, context);
}
