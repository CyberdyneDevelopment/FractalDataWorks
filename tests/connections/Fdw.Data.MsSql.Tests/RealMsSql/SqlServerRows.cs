using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Results;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>Reads the rows of a SQL Server answer: as dictionaries, or as records through their generated mapper, as a connection does.</summary>
internal static class SqlServerRows
{
    /// <summary>Reads every row of the answer's first set as a dictionary keyed by column, a database null as null.</summary>
    /// <param name="reader">The open reader.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The rows.</returns>
    internal static async Task<List<Dictionary<string, object?>>> Read(SqlDataReader reader, CancellationToken cancellationToken)
    {
        var rows = new List<Dictionary<string, object?>>();
        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++)
                row[reader.GetName(i)] = await reader.IsDBNullAsync(i, cancellationToken) ? null : reader.GetValue(i);

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Reads the answer as a collection of <typeparamref name="T"/>'s element type.</summary>
    /// <typeparam name="T">The collection asked for.</typeparam>
    /// <param name="reader">The open reader.</param>
    /// <param name="container">The container the rows are of.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The rows, or why one could not be mapped.</returns>
    internal static async Task<IGenericResult<T>> ReadAs<T>(SqlDataReader reader, IDataContainer container, CancellationToken cancellationToken)
    {
        if (typeof(T).IsAssignableFrom(typeof(List<Dictionary<string, object?>>)))
            return GenericResult<T>.Success((T)(object)await Read(reader, cancellationToken));

        var mapper = PocoMapperCollection.ByName(typeof(T).GetGenericArguments()[0].Name);
        mapper.ShouldNotBe(PocoMapperCollection.NotFound);

        var records = mapper.CreateList();
        while (await reader.ReadAsync(cancellationToken))
        {
            var record = mapper.MapFromReader(reader, container, NullLogger.Instance);
            if (record.IsFailure)
                return record.ToNewResult<T>();

            records.Add(record.Value);
        }

        return GenericResult<T>.Success((T)records);
    }
}
