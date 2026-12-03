using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Logging;
using Fdw.Conventions;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Rows;
using Fdw.Data.MsSql.Logging;
using Fdw.Data.MsSql.Results;
using Fdw.Data.MsSql.Translators;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Connections.Sql;

namespace Fdw.Data.MsSql;

/// <summary>
/// Translates UpdateCommand to T-SQL UPDATE statement.
/// </summary>
/// <remarks>
/// <para>
/// Builds T-SQL UPDATE statements with:
/// <list type="bullet">
/// <item>UPDATE - container's physical name</item>
/// <item>SET clause - from container schema and command data (excludes PK and identity)</item>
/// <item>WHERE clause - from Filter expression or primary key match</item>
/// </list>
/// </para>
/// <para>
/// Excludes primary key and identity columns from SET clause.
/// Uses Filter expression for WHERE clause, or falls back to primary key if available.
/// </para>
/// </remarks>
[TypeOption(typeof(MsSqlDataCommandTranslators), "Update", RestrictToCurrentCompilation = true)]
public sealed class MsSqlUpdateTranslator : MsSqlDataCommandTranslatorBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MsSqlUpdateTranslator"/> class.
    /// </summary>
    public MsSqlUpdateTranslator()
        : base("Update")
    {
    }

    /// <inheritdoc />
    /// <remarks>Read from what this translator emits: an UPDATE.</remarks>
    public override IReadOnlyList<string> Operations => ["Update"];

    /// <summary>
    /// Base Translate - dispatches to typed overload or returns error for invalid command types.
    /// </summary>
    public override Task<IGenericResult<SqlCommand>> Translate(
        IDataCommand command,
        IStorageContainer container,
        CancellationToken cancellationToken = default)
    {
        if (command is IFilterableCommand filterableCommand)
        {
            return Translate(filterableCommand, container, cancellationToken);
        }

        return Task.FromResult(
            GenericResult<SqlCommand>.Failure(
                MsSqlTranslatorLog.InvalidCommandType(
                    NullLogger<MsSqlUpdateTranslator>.Instance,
                    "MsSqlUpdateTranslator",
                    "IFilterableCommand with IDataCommandWithInput",
                    command.GetType().Name)));
    }

    /// <summary>
    /// Translates an IFilterableCommand with input data to a T-SQL UPDATE statement.
    /// Overload resolution ensures this method is called for UpdateCommand instances.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Cannot be static - overload resolution pattern requires instance method")]
    public Task<IGenericResult<SqlCommand>> Translate(
        IFilterableCommand command,
        IStorageContainer container,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (container == null)
            {
                return Task.FromResult(
                    GenericResult<SqlCommand>.Failure(MsSqlDataResultCodes.ByName("ContainerNull")));
            }

            // Validate container path is a database path
            if (container.Path is not IDatabasePath dbPath)
            {
                return Task.FromResult(
                    GenericResult<SqlCommand>.Failure(MsSqlDataResultCodes.ByName("InvalidContainerPath")));
            }

            // Get entity data from command
            var dataObj = GetCommandData(command);
            if (dataObj == null)
            {
                return Task.FromResult(
                    GenericResult<SqlCommand>.Failure(
                        MsSqlDataResultCodes.ByName("MissingInputData"),
                        ResultDetails.Create("CommandType", "UpdateCommand")));
            }

            // A soft-deleting update also flags the matching rows deleted (FDW-1107).
            var soft = MsSqlSoftDeleteSql.For(command, container, dbPath.Dialect, allowAbsentSet: false);
            if (soft.Problem is not null)
                return Task.FromResult(MsSqlSoftDeleteSql.Refusal(soft));

            // A value a date column cannot take is refused here, with its own code, not left for SQL Server (FDW-4726).
            var refused = MsSqlDateValues.Refusal(container.Name, UpdatableFields(container), new[] { dataObj })
                ?? MsSqlDateValues.Refusal(container.Name, container.Schema.Fields, command.Filter);
            if (refused is not null)
                return Task.FromResult(refused.ToNewResult<SqlCommand>());

            // An update writes the fields it states, or a record built to update writes what it carries; one that could set a field its read withheld to
            // its default is refused, never sent (FDW-8698).
            var choice = UpdateScope.Of(command, dataObj, container.Schema.Fields, UpdatableFields(container));
            if (choice.Problem is { } problem)
                return Task.FromResult(GenericResult<SqlCommand>.Failure(UpdateScopeLog.Refused(NullLogger<MsSqlUpdateTranslator>.Instance, container.Name, problem)));

            // Build UPDATE statement with strongly-typed Filter property (no reflection!)
            var sqlCommand = BuildUpdateStatement(container, dbPath, dataObj, command.Filter, soft, ReturnedColumnsOf(command, container), choice.Fields);

            return Task.FromResult(GenericResult<SqlCommand>.Success(sqlCommand));
        }
        catch (MissingPrimaryKeyException ex)
        {
            return Task.FromResult(
                GenericResult<SqlCommand>.Failure(
                    MsSqlDataResultCodes.ByName("MissingPrimaryKeyValue"),
                    ResultDetails.Create("Container", ex.ContainerName, "PrimaryKeyField", ex.PrimaryKeyField)));
        }
        catch (NullPrimaryKeyException ex)
        {
            return Task.FromResult(
                GenericResult<SqlCommand>.Failure(
                    MsSqlDataResultCodes.ByName("NullPrimaryKeyValue"),
                    ResultDetails.Create("PrimaryKeyField", ex.PrimaryKeyField)));
        }
        catch (Exception ex)
        {
            return Task.FromResult(
                GenericResult<SqlCommand>.Failure(
                    MsSqlDataResultCodes.ByName("UpdateTranslationFailed"),
                    ResultDetails.Create("ErrorMessage", ex.Message)));
        }
    }

    /// <summary>
    /// The columns an update may set: the container's fields without the primary key's columns and without the identity, computed and
    /// system-provided columns. System-provided columns (e.g. RowId via
    /// newsequentialid(), audit CreateDate/ModifyDate, IsCurrent/IsDeleted version flags) must not appear in SET: including RowId there violates child FK constraints
    /// (FK_*_RowId) on version-on-write parents.
    /// </summary>
    /// <remarks>
    /// The primary key's columns are never in SET, with a filter or without one (FDW-6309): without a filter the key is the WHERE, and
    /// with one a record that carries its key would write that one key value onto every row the filter matches.
    /// </remarks>
    private static List<IField> UpdatableFields(IStorageContainer container)
    {
        var keyColumns = container.PrimaryKeyFieldNames();
        return container.Schema.Fields
            .Where(f =>
                !keyColumns.Contains(f.Name, StringComparer.OrdinalIgnoreCase)
                && !f.IsIdentity
                && !f.IsComputed
                && !f.IsSystemProvided)
            .ToList();
    }

    /// <summary>
    /// Builds a complete T-SQL UPDATE statement.
    /// </summary>
    [ConventionOverride(MaxCyclomaticComplexity = 15)]  // SQL UPDATE builder with field filtering, reflection, and conditional WHERE clause (filter vs primary key)
    private static SqlCommand BuildUpdateStatement(
        IStorageContainer container,
        IDatabasePath dbPath,
        object data,
        IFilterExpression? filter,
        MsSqlSoftDeleteFragments soft,
        IReadOnlyList<string> returned,
        IReadOnlyList<IField> updateFields)
    {
        var dialect = dbPath.Dialect;

        if (updateFields.Count == 0)
        {
            throw new InvalidOperationException($"Container {container.Name} has no updatable fields");
        }

        var settable = SettableFields(updateFields, data);
        var fieldNames = settable.Select(s => s.Name).ToList();

        if (fieldNames.Count == 0)
        {
            throw new InvalidOperationException(
                $"Data object has no properties matching updatable fields for container {container.Name}");
        }

        // Build SET clause
        var prefix = dialect.ParameterPrefix;
        var auditStamps = MsSqlModifyAuditColumns.Declared(container)
            .Select(a => $"{dialect.QuoteIdentifier(a.Column)} = {a.Expression}");
        var setClause = string.Join(", ", fieldNames.Select(f => $"{dialect.QuoteIdentifier(f)} = {prefix}set_{f}").Concat(auditStamps).Concat(soft.SetClauses(null, onlyWhenMarked: true)));

        // Build initial UPDATE statement
        var sql = $"UPDATE {BuildQualifiedTableName(dbPath)} SET {setClause}"
            + (returned.Count == 0 ? string.Empty : $" OUTPUT {string.Join(", ", returned.Select(c => $"inserted.{dialect.QuoteIdentifier(c)}"))}");

        // Get SqlCommand
        var command = CreateCommand(sql);
        command.Parameters.AddRange(soft.Parameters.ToArray());

        // Add SET parameters from data object
        foreach (var (name, value, type) in settable)
        {
            if (type is null)
                AddParameter(command, $"set_{name}", value);
            else
                AddParameter(command, $"set_{name}", value, type);
        }

        // Build WHERE clause
        if (filter?.Root != null)
        {
            // Use provided filter
            var whereClause = BuildWhereClause(filter, dialect, (n, v) => AddFilterParameter(command, n, v), null, $"{prefix}where_");
            command.CommandText += $" WHERE {whereClause}";
        }
        else
        {
            // The statement states no rows, so the container's primary key does: every column of it, never the first alone, or an UPDATE
            // writes every row that shares one column's value (FDW-6309). The key columns are the WHERE and so are not in SET.
            var keyNames = container.PrimaryKeyFieldNames();
            if (keyNames.Count == 0)
            {
                throw new InvalidOperationException($"Container {container.Name} has no primary key and no filter provided");
            }

            var conditions = new List<string>(keyNames.Count);
            for (var i = 0; i < keyNames.Count; i++)
            {
                var keyName = keyNames[i];
                var keyField = container.Schema.Fields.FirstOrDefault(f => string.Equals(f.Name, keyName, StringComparison.OrdinalIgnoreCase));
                if (keyField == null)
                {
                    throw new InvalidOperationException($"Container {container.Name} has no primary key and no filter provided");
                }

                // No filter and no key in the record names no rows; an UPDATE without a WHERE writes every row, so it is refused.
                if (!RowValues.TryRead(data, keyField.Name, out var keyValue, out _))
                {
                    throw new MissingPrimaryKeyException(container.Name, keyField.Name);
                }

                if (keyValue == null)
                {
                    throw new NullPrimaryKeyException(keyField.Name);
                }

                var parameterName = keyNames.Count == 1 ? "where_pk" : $"where_pk{i}";
                AddFilterParameter(command, parameterName, keyValue);
                conditions.Add($"{dialect.QuoteIdentifier(keyField.Name)} = {prefix}{parameterName}");
            }

            command.CommandText += $" WHERE {string.Join(" AND ", conditions)}";
        }

        return command;
    }

    // Only the fields the record has. The record is read the one way every route reads it (RowValues), so a dictionary record, which is what a pipeline's Update
    // load carries, sets its columns as an entity record does. A null a dictionary record gives takes its column's type, as an insert's does.
    private static List<(string Name, object? Value, Type? Type)> SettableFields(IReadOnlyList<IField> updateFields, object data)
    {
        var settable = new List<(string Name, object? Value, Type? Type)>();
        foreach (var field in updateFields)
        {
            if (MsSqlModifyAuditColumns.Is(field.Name)
                || !RowValues.TryReadForBinding(data, field.Name, field.FieldType.ClrType, out var value, out var bindingType))
            {
                continue;
            }

            settable.Add((field.Name, value, bindingType));
        }

        return settable;
    }

    /// <summary>
    /// Sentinel exception used to signal a record that does not carry the primary key to the Translate method.
    /// </summary>
    private sealed class MissingPrimaryKeyException : InvalidOperationException
    {
        public MissingPrimaryKeyException()
        {
            ContainerName = string.Empty;
            PrimaryKeyField = string.Empty;
        }

        public MissingPrimaryKeyException(string message)
            : base(message)
        {
            ContainerName = string.Empty;
            PrimaryKeyField = string.Empty;
        }

        public MissingPrimaryKeyException(string message, Exception innerException)
            : base(message, innerException)
        {
            ContainerName = string.Empty;
            PrimaryKeyField = string.Empty;
        }

        public MissingPrimaryKeyException(string containerName, string fieldName)
            : base($"Record for container '{containerName}' does not carry primary key '{fieldName}'")
        {
            ContainerName = containerName;
            PrimaryKeyField = fieldName;
        }

        public string ContainerName { get; }

        public string PrimaryKeyField { get; }
    }

    /// <summary>
    /// Sentinel exception used to signal a null primary key value to the Translate method.
    /// </summary>
    private sealed class NullPrimaryKeyException : InvalidOperationException
    {
        public NullPrimaryKeyException()
        {
            PrimaryKeyField = string.Empty;
        }

        public NullPrimaryKeyException(string fieldName)
            : base($"Primary key '{fieldName}' is null")
        {
            PrimaryKeyField = fieldName;
        }

        public NullPrimaryKeyException(string message, Exception innerException)
            : base(message, innerException)
        {
            PrimaryKeyField = string.Empty;
        }

        public string PrimaryKeyField { get; }
    }
}
