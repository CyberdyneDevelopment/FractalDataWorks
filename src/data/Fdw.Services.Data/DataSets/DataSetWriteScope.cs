using System;
using System.Collections.Generic;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Logging;
using Fdw.Web.RestEndpoints.Query;

namespace Fdw.Services.Data;

/// <summary>
/// The write a data set with its own filters sends its source (FDW-5069): narrowed to the rows the filters keep, so a write through the data
/// set never touches a row outside it.
/// </summary>
/// <remarks>
/// <para>
/// The data set's filters (<see cref="DataSetFilters"/>) are put in the source's names, as a read puts them. A command that can be narrowed
/// (<see cref="IScopeNarrowableCommand"/>: an update, a delete) is sent narrowed. Each row of a command that carries rows
/// (<see cref="IRowInputCommand"/>: an insert) is checked against them before anything is sent, and one outside them refuses the whole write.
/// Any other write (a bulk update or delete, an upsert, whose rows are chosen inside the connection) cannot be narrowed here and is refused,
/// never sent unscoped.
/// </para>
/// <para>A data set with no filters sends every write unchanged.</para>
/// </remarks>
internal static class DataSetWriteScope
{
    /// <summary>Gets the write to send the source.</summary>
    /// <param name="context">The data set written through.</param>
    /// <param name="command">The write.</param>
    /// <param name="fieldMappings">The source's logical-to-physical names, if it maps any.</param>
    /// <param name="sourceName">The source, for the messages.</param>
    /// <returns>The write to send, or the refusal of a write the data set's filters do not allow.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    [ReturnsResultCodes(31008)]
    public static Result<IDataCommand> For(
        DataSetExecutionContext context, IDataCommand command, IReadOnlyDictionary<string, string>? fieldMappings, string sourceName)
    {
        var own = DataSetFilters.Expression(context.Config, context.Logger);
        if (!own.HasSucceeded(out var ownValue))
            return own.PassUp<IDataCommand>();
        if (ownValue is not { Root: not null } filters)
            return Result<IDataCommand>.Succeeded(command);

        var scope = context.Pushdown.TranslateToPhysical(filters, fieldMappings);
        if (!scope.HasSucceeded(out var scopeValue))
            return scope.Caused(DataGatewayLogger<DataSetExecutionContext>.FilterTranslationFailed(context.Logger.ForOwner<DataSetExecutionContext>(), sourceName, (scope.IsFailure ? scope.FailureReason().Message : scope.CurrentMessage ?? string.Empty))).WithoutValue().PassUp<IDataCommand>();
        if (scopeValue is not { Root: { } root } physical)
            return Result<IDataCommand>.Succeeded(command);

        if (command is IScopeNarrowableCommand narrowable)
            return Result<IDataCommand>.Succeeded(narrowable.NarrowedTo(physical));

        if (command is IRowInputCommand rows)
            return RowsInside(context, rows, root);

        return Failure.From(DataGatewayLogger<DataSetExecutionContext>.FilteredDataSetWriteNotScopable(context.Logger.ForOwner<DataSetExecutionContext>(), context.Config.Name, command.CommandType));
    }

    // Each row the command writes, read as its values in the source's names, must satisfy the data set's filters; the command is sent
    // unchanged when every row does.
    [ReturnsResultCodeRange(21204, 21205)]
    [ReturnsResultCodes(21005, 31008, 91010)]
    private static Result<IDataCommand> RowsInside(DataSetExecutionContext context, IRowInputCommand command, IFilterNode scope)
    {
        var index = 0;
        foreach (var row in command.InputRows)
        {
            if (row is null)
                return Failure.From(DataGatewayLogger<DataSetExecutionContext>.FilteredDataSetInsertRowUnreadable(context.Logger.ForOwner<DataSetExecutionContext>(), context.Config.Name, index, "the row is null"));

            var values = row is DataRecord record
                ? Result<Dictionary<string, object?>>.Succeeded(new Dictionary<string, object?>(record.ToDictionary(), StringComparer.OrdinalIgnoreCase))
                : DataSetExecutionHelpers.ObjectToDictionary(row, context.Logger);
            if (!values.HasSucceeded(out var valuesValue))
                return values.Caused(DataGatewayLogger<DataSetExecutionContext>.FilteredDataSetInsertRowUnreadable(context.Logger.ForOwner<DataSetExecutionContext>(), context.Config.Name, index, (values.IsFailure ? values.FailureReason().Message : values.CurrentMessage ?? string.Empty))).WithoutValue().PassUp<IDataCommand>();
            if (valuesValue is not { } read)
                return Failure.From(DataGatewayLogger<DataSetExecutionContext>.FilteredDataSetInsertRowUnreadable(context.Logger.ForOwner<DataSetExecutionContext>(), context.Config.Name, index, "the row has no values"));

            var inside = InMemoryQuery.Matches(read, scope, context.Logger);
            if (!inside.HasSucceeded(out var isInside))
                return inside.PassUp<IDataCommand>();
            if (!isInside)
                return Failure.From(DataGatewayLogger<DataSetExecutionContext>.FilteredDataSetInsertRowOutsideFilter(context.Logger.ForOwner<DataSetExecutionContext>(), context.Config.Name, index));

            index++;
        }

        return Result<IDataCommand>.Succeeded(command);
    }
}
