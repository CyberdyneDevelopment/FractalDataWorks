using System;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Connections.Sql;

/// <summary>
/// State threaded through the recursive building of a WHERE clause: the dialect, where a parameter is added, the parameter prefix, the number of
/// parameters written so far and the table that qualifies a bare column. It is public only so the public SQL filter node handlers
/// (<see cref="FilterNodes.SqlFilterNodeHandlers"/>) can name it; it has no public member and is made by the translator.
/// </summary>
public sealed class SqlBuildContext
{
    internal SqlBuildContext(ISqlDialect dialect, Action<string, object?> addParam, string parameterPrefix, string? primaryQualifier)
    {
        Dialect = dialect;
        AddParam = addParam;
        ParameterPrefix = parameterPrefix;
        PrimaryQualifier = primaryQualifier;
    }

    internal ISqlDialect Dialect { get; }

    internal Action<string, object?> AddParam { get; }

    internal string ParameterPrefix { get; }

    internal int ParameterCounter { get; set; }

    // The table a bare column name belongs to; inside a related rows condition it is that condition's alias.
    internal string? PrimaryQualifier { get; set; }

    // What the statement can read besides its own table; null for a statement that reads no other table.
    internal SqlRelatedTables? Related { get; set; }

    // The alias of the related rows condition being built, which a nested one matches its key fields against; null outside any.
    internal string? RelatedAlias { get; set; }

    // The number of related rows aliases written, so each condition's alias is its own.
    internal int RelatedCounter { get; set; }
}
