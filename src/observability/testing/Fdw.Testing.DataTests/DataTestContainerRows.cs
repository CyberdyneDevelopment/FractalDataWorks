using System;
using System.Collections.Generic;
using Fdw.Schema;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Logging;

namespace Fdw.Testing.DataTests;

/// <summary>Reads some fields of a container's rows, as a stream through the data gateway.</summary>
internal static class DataTestContainerRows
{
    /// <summary>Hands the fields of each row to <paramref name="check"/> until it refuses one.</summary>
    /// <param name="context">What the step reads through.</param>
    /// <param name="address">The container.</param>
    /// <param name="fields">The fields.</param>
    /// <param name="filter">The filter, in the text grammar of a load step's filter expression; null reads every row.</param>
    /// <param name="check">Checks the values of one row, in the order of <paramref name="fields"/>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Success when every row was read and none refused; otherwise the refusal, or why the container could not be read.</returns>
    /// <remarks>
    /// Whole rows are read, keys and metadata included, and the query states no projection: a container read in pages of its primary key refuses a
    /// projection that leaves the key out, and a step does not know the key.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Read(
        DataTestRunContext context,
        DataTestContainerAddress address,
        IReadOnlyList<string> fields,
        string? filter,
        Func<object?[], Result> check,
        CancellationToken cancellationToken)
    {
        var query = Query(context, address, filter);
        if (!query.HasSucceeded(out var queryValue)) return query.PassUp();

        var opened = await context.Gateway.OpenRecordSource(
            queryValue!, new DataStoreTarget(address.DataStore, address.Path, address.Container), cancellationToken).ConfigureAwait(false);
        if (!opened.HasSucceeded(out var openedValue)) return opened.PassUp();
        if (openedValue is not { } source)
            return Failure.From(DataTestRunLog<DataTestRunContext>.NoContainerSource(context.Logger, address.ToString()));

        await using (source.ConfigureAwait(false))
        {
            int[] ordinals = [.. fields.Select(source.Schema.GetFieldOrdinal)];
            if (Array.FindIndex(ordinals, ordinal => ordinal < 0) is var absent and >= 0)
                return Failure.From(DataTestRunLog<DataTestRunContext>.FieldNotReturned(context.Logger, address.ToString(), fields[absent]));

            await foreach (var record in source.Read(cancellationToken).ConfigureAwait(false))
            {
                if (!record.HasSucceeded(out var recordValue)) return record.PassUp();

                var checkedRow = check([.. ordinals.Select(ordinal => recordValue[ordinal])]);
                if (!checkedRow.IsSuccess) return checkedRow;
            }

            return Result.Succeeded();
        }
    }

    [ReturnsResultCodes(20216, 91010)]
    [ReturnsResultCodeRange(20205, 20207)]
    private static Result<QueryCommand<Dictionary<string, object?>>> Query(
        DataTestRunContext context, DataTestContainerAddress address, string? filter)
    {
        if (filter is null)
            return Result<QueryCommand<Dictionary<string, object?>>>.Succeeded(
                new QueryCommand<Dictionary<string, object?>> { ReturnedDatumTypes = AllButPrivileged() });

        var parsed = context.Filter(address.ToString(), filter);
        return !parsed.HasSucceeded(out var parsedValue)
            ? parsed.PassUp<QueryCommand<Dictionary<string, object?>>>()
            : Result<QueryCommand<Dictionary<string, object?>>>.Succeeded(new QueryCommand<Dictionary<string, object?>>
            {
                Filter = parsedValue,
                ReturnedDatumTypes = AllButPrivileged(),
            });
    }

    private static IDatumType[] AllButPrivileged() =>
        [.. DatumTypes.All().Where(type => !string.Equals(type.Name, DatumTypes.Privileged.Name, StringComparison.Ordinal))];
}
