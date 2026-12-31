#pragma warning disable CS1591
using System;
using System.Data.Common;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Conventions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Types.MsSql.Logging;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Types.MsSql;

/// <summary>
/// Ensures the types schema and tables exist in the database.
/// </summary>
public static class TypesSchemaInitializer
{
    private static readonly string[] GoSeparators = ["\r\nGO\r\n", "\nGO\n", "\r\nGO", "\nGO"];

    /// <summary>
    /// Ensures the types schema and all required tables exist in the database.
    /// </summary>
    /// <param name="connectionString">Connection string to the database.</param>
    /// <param name="logger">Optional logger for diagnostic information.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result indicating success or failure.</returns>
    [ConventionOverride(MaxCyclomaticComplexity = 15)]  // DDL initialization — validation, resource loading, batch execution, error handling
    [ReturnsResultCodes(31000, 61000, 71002)]
    public static async Task<Result> EnsureTypesSchema(
        string connectionString,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        var log = (logger ?? NullLogger.Instance).ForOwner<SqlConnection>();
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return Failure.From(MsSqlTypesResultCodes.InvalidConnectionString, log);
        }

        try
        {
            TypesSchemaLog<SqlConnection>.EnsuringSchema(log);

            var ddl = GetEmbeddedDdl();
            if (string.IsNullOrWhiteSpace(ddl))
            {
                TypesSchemaLog<SqlConnection>.DdlNotLoaded(log);
                return Failure.From(MsSqlTypesResultCodes.DdlResourceNotFound, log);
            }

            using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

            var batches = ddl.Split(GoSeparators, StringSplitOptions.RemoveEmptyEntries);

            foreach (var batch in batches)
            {
                var trimmedBatch = batch.Trim();
                if (string.IsNullOrWhiteSpace(trimmedBatch))
                {
                    continue;
                }

                using var command = connection.CreateCommand();
                command.CommandText = trimmedBatch;
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            TypesSchemaLog<SqlConnection>.SchemaEnsured(log);
            return Result.Succeeded();
        }
        catch (SqlException ex)
        {
            TypesSchemaLog<SqlConnection>.SchemaStatementFailed(log, ex, ex.Message);
            return Failure.From(MsSqlTypesResultCodes.SchemaInitializationFailed, log, ResultDetails.Create().With("ErrorMessage", ex.Message));
        }
        catch (Exception ex)
        {
            TypesSchemaLog<SqlConnection>.SchemaInitializationFailed(log, ex, ex.Message);
            return Failure.From(MsSqlTypesResultCodes.SchemaInitializationFailed, log, ResultDetails.Create().With("ErrorMessage", ex.Message));
        }
    }

    private static string GetEmbeddedDdl()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resourceName = "Fdw.Types.MsSql.Sql.TypesSchema.sql";

        using var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream == null)
        {
            return string.Empty;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
