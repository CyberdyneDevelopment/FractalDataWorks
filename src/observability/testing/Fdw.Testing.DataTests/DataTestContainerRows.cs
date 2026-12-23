using System;
using System.Collections.Generic;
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
    public static async Task<IGenericResult> Read(
        DataTestRunContext context,
        DataTestContainerAddress address,
        IReadOnlyList<string> fields,
        string? filter,
        Func<object?[], IGenericResult> check,
        CancellationToken cancellationToken)
    {
        var query = Query(context, address, filter);
        if (query.IsFailure) return query;

        var opened = await context.Gateway.OpenRecordSource(
            query.Value!, new DataStoreTarget(address.DataStore, address.Path, address.Container), cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure) return opened;
        if (opened.Value is not { } source)
            return GenericResult.Failure(DataTestRunLog.NoContainerSource(context.Logger, address.ToString()));

        await using (source.ConfigureAwait(false))
        {
            int[] ordinals = [.. fields.Select(source.Schema.GetFieldOrdinal)];
            if (Array.FindIndex(ordinals, ordinal => ordinal < 0) is var absent and >= 0)
                return GenericResult.Failure(DataTestRunLog.FieldNotReturned(context.Logger, address.ToString(), fields[absent]));

            await foreach (var record in source.Read(cancellationToken).ConfigureAwait(false))
            {
                if (record.IsFailure) return record;

                var checkedRow = check([.. ordinals.Select(ordinal => record.Value[ordinal])]);
                if (checkedRow.IsFailure) return checkedRow;
            }

            return GenericResult.Success();
        }
    }

    private static IGenericResult<QueryCommand<Dictionary<string, object?>>> Query(
        DataTestRunContext context, DataTestContainerAddress address, string? filter)
    {
        if (filter is null)
            return GenericResult<QueryCommand<Dictionary<string, object?>>>.Success(
                new QueryCommand<Dictionary<string, object?>> { IncludeKeys = true, IncludeMetadata = true, IncludeDescriptions = true });

        var parsed = context.Filter(address.ToString(), filter);
        return parsed.IsFailure
            ? parsed.ToNewResult<QueryCommand<Dictionary<string, object?>>>()
            : GenericResult<QueryCommand<Dictionary<string, object?>>>.Success(new QueryCommand<Dictionary<string, object?>>
            {
                Filter = parsed.Value,
                IncludeKeys = true,
                IncludeMetadata = true,
                IncludeDescriptions = true,
            });
    }
}
