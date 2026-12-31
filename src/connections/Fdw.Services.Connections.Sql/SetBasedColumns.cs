using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Logging;
using Fdw.Commands.Data.Deletes;
using Fdw.Commands.Data.Logging;
using Fdw.Commands.Data.Updates;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Sql;

/// <summary>
/// Checks a set-based write's columns against its target (FDW-4953, FDW-4954): every column is one the container declares, and
/// no column a bulk update sets is one the database computes or numbers itself.
/// </summary>
public static class SetBasedColumns
{
    /// <summary>Describes the first thing wrong with a bulk update's options for the container, or returns <see langword="null"/>.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="options">The bulk update's options.</param>
    /// <param name="container">The target.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    [ReturnsResultCodeRange(22070, 22075)]
    public static IGenericMessage? Problem<TOwner>(BulkUpdateOptions options, IStorageContainer container, ILogger<TOwner> logger)
    {
        var general = options.FirstProblem();
        if (general is not null)
            return general;

        var unknown = Undeclared(container, options.StagedColumns);
        if (unknown is not null)
            return BulkUpdateOptionsLog<TOwner>.ColumnNotDeclared(logger, container.Name, unknown);

        var unsettable = options.SetColumns.FirstOrDefault(column => Field(container, column) is { } field && (field.IsIdentity || field.IsComputed));
        return unsettable is null ? null : BulkUpdateOptionsLog<TOwner>.ColumnNotSettable(logger, unsettable);
    }

    /// <summary>
    /// Resolves the write columns of a bulk update whose columns a selection chooses (FDW-8719): the column list, datum type list or all, read against the
    /// container's updatable fields and the first source row, which is every row's shape. Options that list their columns are returned as they are.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="options">The bulk update's options.</param>
    /// <param name="container">The target.</param>
    /// <param name="rows">The source rows.</param>
    /// <param name="updatable">
    /// Gives the container's fields an update may set, as the connection's own update translator says. Asked only when a selection is resolved: options that
    /// list their columns never read the container's keys or fields for it (r846: computing it for every bulk update read the keys a listed update never needs).
    /// </param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Options that list their columns, or the refusal.</returns>
    [ReturnsResultCodes(20101)]
    public static Result<BulkUpdateOptions> Resolved<TOwner>(
        BulkUpdateOptions options, IStorageContainer container, IEnumerable rows, Func<IStorageContainer, IReadOnlyList<IField>> updatable, ILogger<TOwner> logger)
    {
        if (options.Selection is not { } selection)
            return Result<BulkUpdateOptions>.Succeeded(options);

        var choice = UpdateScope.Chosen(selection, FirstRowOf(rows, container), container.Schema.Fields, updatable(container));
        return choice.Problem is { } problem
            ? Failure.From(UpdateScopeLog<TOwner>.Refused(logger, container.Name, problem))
            : Result<BulkUpdateOptions>.Succeeded(options.WithResolvedColumns([.. choice.Fields.Select(field => field.Name)]));
    }

    /// <summary>
    /// Gives the right-hand side of one column's assignment in a set-based update (FDW-8719): the staged value, or the staged value kept only when it is not
    /// a null when the options skip nulls.
    /// </summary>
    /// <param name="options">The bulk update's options, resolved.</param>
    /// <param name="staged">The staged value, already quoted: <c>s.[Name]</c>.</param>
    /// <param name="current">The row's own value, already quoted: <c>t.[Name]</c>.</param>
    /// <returns>The expression the SET writes.</returns>
    public static string Assigned(BulkUpdateOptions options, string staged, string current)
        => options.NullHandling is { } handling && !handling.Writes(null) ? $"COALESCE({staged}, {current})" : staged;

    // A table with no row has none to read the columns from: the container's own fields stand for the row, each carried and null.
    private static object FirstRowOf(IEnumerable rows, IStorageContainer container)
    {
        foreach (var row in rows)
            return row;

        return container.Schema.Fields.ToDictionary(field => field.Name, _ => (object?)null, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Describes the first thing wrong with a bulk delete's options for the container, or returns <see langword="null"/>.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="options">The bulk delete's options.</param>
    /// <param name="container">The target.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    [ReturnsResultCodeRange(22110, 22113)]
    public static IGenericMessage? Problem<TOwner>(BulkDeleteOptions options, IStorageContainer container, ILogger<TOwner> logger)
    {
        var general = options.FirstProblem();
        if (general is not null)
            return general;

        var unknown = Undeclared(container, options.KeyColumns);
        return unknown is null
            ? null
            : BulkDeleteOptionsLog<TOwner>.ColumnNotDeclared(logger, container.Name, unknown);
    }

    /// <summary>Gives the name the container declares for a column, matched ignoring case.</summary>
    /// <param name="container">The target.</param>
    /// <param name="column">The column as the options name it; the options' <c>Problem</c> check has found the container declares it.</param>
    /// <returns>The declared name.</returns>
    public static string Declared(IStorageContainer container, string column)
    {
        return Field(container, column) is { } field
            ? field.Name
            : throw new InvalidOperationException($"Container {container.Name} does not declare column '{column}'");
    }

    /// <summary>Lists the declared names of <paramref name="columns"/>, in order.</summary>
    /// <param name="container">The target.</param>
    /// <param name="columns">The columns as the options name them.</param>
    /// <returns>The declared names.</returns>
    public static IReadOnlyList<string> Declared(IStorageContainer container, IReadOnlyList<string> columns)
    {
        return columns.Select(column => Declared(container, column)).ToList();
    }

    private static IField? Field(IStorageContainer container, string column)
        => container.Schema.Fields.FirstOrDefault(field => string.Equals(field.Name, column, StringComparison.OrdinalIgnoreCase));

    // The first column the container does not declare, or null when it declares every one.
    private static string? Undeclared(IStorageContainer container, IReadOnlyList<string> columns)
        => columns.FirstOrDefault(column => Field(container, column) is null);
}
