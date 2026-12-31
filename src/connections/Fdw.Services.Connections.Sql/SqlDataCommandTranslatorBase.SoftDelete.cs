using Fdw.Results;
using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.SoftDeletes;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Commands.Data.Logging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Sql;

// What every SQL translator shares about a soft delete: the UPDATE it runs in place of a DELETE, and the refusal of an Update
// that carries soft-delete options. How a mode picks its rows is the mode's own (ISoftDeleteMode); a translator for a kind that
// has a statement of its own for a soft delete (MsSql) does not call this.
public abstract partial class SqlDataCommandTranslatorBase<TCommand>
{
    private const string SoftDeleteFlagParameter = "fdw_sd_flag";
    private const string SoftDeleteConditionParameter = "fdw_sd_match";

    /// <summary>
    /// Builds the UPDATE a soft delete runs in place of a DELETE: set the deleted-flag column (and the deleted-at column when named),
    /// skip rows already holding the flag value, and take the rows from the command's filter and the conditions its mode adds.
    /// </summary>
    /// <param name="table">The quoted, qualified table name.</param>
    /// <param name="dialect">The dialect that quotes identifiers and names parameters.</param>
    /// <param name="options">The soft-delete options the command carries.</param>
    /// <param name="container">The container the command writes to; every column the options name must be declared on it.</param>
    /// <param name="now">The expression that gives the database's current time, stamped on the deleted-at column.</param>
    /// <param name="filterPredicate">The command's WHERE predicate, or <see langword="null"/> when it has no filter.</param>
    /// <param name="addParameter">Adds a named parameter to the command being built.</param>
    /// <param name="logger">The logger a refusal of the options is written to.</param>
    /// <returns>The UPDATE statement.</returns>
    /// <exception cref="InvalidOperationException">
    /// <see cref="SoftDeleteProblem"/> refuses the options: the translator answers that check before it builds the statement, so this is a translator that
    /// skipped it. The exception states the refusal's code.
    /// </exception>
    protected static string BuildSoftDeleteUpdate(
        string table,
        ISqlDialect dialect,
        SoftDeleteOptions options,
        IStorageContainer container,
        string now,
        string? filterPredicate,
        Action<string, object?> addParameter,
        ILogger<SqlDataCommandTranslatorBase<TCommand>> logger)
    {
        if (SoftDeleteProblem(options, container, dialect, logger) is { } problem)
            throw new InvalidOperationException(
                $"The soft delete on container {container.Name} reached its statement unchecked; SoftDeleteProblem refuses it with {problem.Code}");

        var p = dialect.ParameterPrefix;
        var flag = dialect.QuoteIdentifier(options.DeletedFlagColumn);
        addParameter(SoftDeleteFlagParameter, options.FlagValue);

        var assignments = new List<string> { $"{flag} = {p}{SoftDeleteFlagParameter}" };
        if (options.DeletedAtColumn is not null)
            assignments.Add($"{dialect.QuoteIdentifier(options.DeletedAtColumn)} = {now}");

        var predicates = new List<string>();
        if (filterPredicate is not null)
            predicates.Add($"({filterPredicate})");

        var conditions = options.Mode.Conditions(options);
        for (var i = 0; i < conditions.Count; i++)
        {
            var parameter = $"{SoftDeleteConditionParameter}{i}";
            addParameter(parameter, conditions[i].Value);
            predicates.Add($"{dialect.QuoteIdentifier(conditions[i].Column)} = {p}{parameter}");
        }

        predicates.Add($"({flag} IS NULL OR {flag} <> {p}{SoftDeleteFlagParameter})");
        return $"UPDATE {table} SET {string.Join(", ", assignments)} WHERE {string.Join(" AND ", predicates)}";
    }

    /// <summary>
    /// Says the first thing wrong with soft-delete options on this container and kind, as its coded message, or <see langword="null"/> when they can be
    /// used (FDW-6952): the options' own problem first, then a column the container does not declare, computes or numbers, then a mode that needs a
    /// source set, which these statements cannot stage. A translator answers it whole before it builds the statement.
    /// </summary>
    /// <param name="options">The soft-delete options the command carries.</param>
    /// <param name="container">The container the command writes to.</param>
    /// <param name="dialect">The dialect, whose name the refusal of a source set states.</param>
    /// <param name="logger">The logger a refusal is written to (FDW-8839).</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    [ReturnsResultCodeRange(20000, 39999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    protected static IGenericMessage? SoftDeleteProblem(SoftDeleteOptions options, IStorageContainer container, ISqlDialect dialect, ILogger<SqlDataCommandTranslatorBase<TCommand>> logger)
    {
        var problem = options.FirstProblem() ?? SoftDeleteColumnProblem(options, container, logger);
        if (problem is null && options.Mode.NeedsSourceSet)
            problem = SoftDeleteOptionsLog<SqlDataCommandTranslatorBase<TCommand>>.AbsentSetNotSupported(logger, dialect.Name);
        return problem;
    }

    /// <summary>Refuses an Update that carries soft-delete options, which a SQL kind without a statement for it cannot apply to an Update.</summary>
    /// <param name="command">The command being translated.</param>
    /// <param name="container">The container the command writes to.</param>
    /// <exception cref="InvalidOperationException">The command carries soft-delete options.</exception>
    protected static void RefuseSoftDeleteOnUpdate(IDataCommand command, IStorageContainer container)
    {
        if (command is ISoftDeletableCommand { SoftDelete: not null })
            throw new InvalidOperationException($"An update of container {container.Name} cannot also soft delete on this connection; send a delete with soft-delete options");
    }

    [ReturnsResultCodeRange(22096, 22098)]
    private static IGenericMessage? SoftDeleteColumnProblem(SoftDeleteOptions options, IStorageContainer container, ILogger<SqlDataCommandTranslatorBase<TCommand>> logger)
    {
        var declared = container.Schema.Fields;
        var names = new List<string> { options.DeletedFlagColumn };
        if (options.DeletedAtColumn is not null)
            names.Add(options.DeletedAtColumn);
        names.AddRange(options.Mode.Conditions(options).Select(c => c.Column));

        var unknown = names.FirstOrDefault(n => !declared.Any(f => string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase)));
        if (unknown is not null)
            return SoftDeleteOptionsLog<SqlDataCommandTranslatorBase<TCommand>>.ColumnNotDeclared(logger, container.Name, unknown);

        var computed = names.FirstOrDefault(n => declared.Any(f => f.IsComputed && string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase)));
        if (computed is not null)
            return SoftDeleteOptionsLog<SqlDataCommandTranslatorBase<TCommand>>.ColumnComputed(logger, computed);

        return declared.Any(f => f.IsIdentity && string.Equals(f.Name, options.DeletedFlagColumn, StringComparison.OrdinalIgnoreCase))
            ? SoftDeleteOptionsLog<SqlDataCommandTranslatorBase<TCommand>>.FlagColumnIsIdentity(logger, options.DeletedFlagColumn)
            : null;
    }
}
