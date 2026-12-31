using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Schema;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Decides whether a read may return a container's Privileged columns (FDW-8718). <see cref="ContainerReads"/> asks it as a part of its judgement, and the
/// configuration gateway asks it for the host's own stores.
/// </summary>
/// <remarks>
/// <para>
/// A read asks for a Privileged column by returning the Privileged datum type (<see cref="IQueryCommand.ReturnedDatumTypes"/>), by projecting the column by name, by grouping by it or by using it
/// in a measure. A column of a join or a union is Privileged by the container it comes from (FDW-11100). A filter or an order on a Privileged column asks for
/// nothing, since it selects nothing.
/// </para>
/// <para>
/// A read that asks is admitted for the explicit system context (the server acting as itself) and for a caller that holds the permission
/// <see cref="MainDataGatewayConfiguration.PrivilegedReadPermission"/> names, answered through <see cref="PermissionCoverage"/> like every other permission check.
/// A read that asks and finds the permission not configured is refused, never admitted: there is no default permission. A read that asks for nothing privileged is
/// never refused here.
/// </para>
/// </remarks>
public static class PrivilegedReads
{
    /// <summary>Says why a reader may not read the privileged columns <paramref name="command"/> asks for, or nothing when it may.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="command">The command about to run.</param>
    /// <param name="container">The container it runs on, in the tree of its store.</param>
    /// <param name="reader">Who reads.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The refusal, or <see langword="null"/> when the read asks for nothing privileged or is admitted.</returns>
    [ReturnsResultCodes(51030, 91030, 101030)]
    public static IGenericMessage? Refusal<TOwner>(IGenericCommand command, IDataContainer container, ContainerReader reader, ILogger<TOwner> logger)
    {
        if (command is not IQueryCommand query || Asked(query, container) is not { } asked)
            return null;

        if (reader.Caller is not { } caller)
            return PrivilegedReadLog<TOwner>.PrivilegedReadCallerNotIdentified(logger, asked.Name);

        if (caller.IsSystemContext)
            return null;

        if (string.IsNullOrWhiteSpace(reader.PrivilegedReadPermission))
            return PrivilegedReadLog<TOwner>.PrivilegedReadPermissionNotConfigured(logger, asked.Name);

        return PermissionCoverage.Covers(caller.Permissions, reader.PrivilegedReadPermission)
            ? null
            : PrivilegedReadLog<TOwner>.PrivilegedReadNotHeld(logger, caller.UserId, asked.Name, reader.PrivilegedReadPermission);
    }

    // The container whose privileged column the query asks for, or null when it asks for none.
    private static IDataContainer? Asked(IQueryCommand query, IDataContainer container)
    {
        if (DatumTypeStatement.Returns(DatumTypes.Privileged, query.ReturnedDatumTypes, query.LeftOutDatumTypes))
            return container;

        var columns = Columns(query).ToList();
        if (columns.Count == 0)
            return null;

        var read = ContainerReads.Read(query, container);
        return columns.Select(column => Holder(column, read)).FirstOrDefault(holder => holder is not null);
    }

    // The container that holds the column as a privileged one. A column that states no container is the first one's that has it.
    private static IDataContainer? Holder((string Name, string? Container, string? Path) column, IReadOnlyList<IDataContainer> read)
    {
        if (column.Container is { } stated)
            return read.FirstOrDefault(held => ContainerReads.IsAt(held.Name, held.Parent.Name, stated, column.Path) && IsPrivileged(held, column.Name));

        return read.FirstOrDefault(held => Has(held, column.Name)) is { } first && IsPrivileged(first, column.Name) ? first : null;
    }

    // The columns whose values the query returns: projected, stacked, grouped by or measured.
    private static IEnumerable<(string Name, string? Container, string? Path)> Columns(IQueryCommand query)
    {
        IReadOnlyList<ProjectionField> projected = query.Projection is { Fields: { Count: > 0 } fields } ? fields : [];
        IReadOnlyList<IUnionBranch> unions = query.Unions is { Count: > 0 } branches ? branches : [];
        IEnumerable<string> grouped = query.Aggregation is { } aggregation
            ? aggregation.GroupByFields.Concat(aggregation.Aggregations.Values.Select(Measured))
            : [];
        return projected.Select(field => (field.PropertyName, field.SourceContainer, (string?)null))
            .Concat(unions.SelectMany(branch => branch.Fields.Select(field => (field.PropertyName, (string?)branch.ContainerName, branch.PathName))))
            .Concat(grouped.Select(name => (name, (string?)null, (string?)null)));
    }

    // A measure is FUNC(column) or FUNC(*).
    private static string Measured(string measure)
    {
        var open = measure.IndexOf('(', StringComparison.Ordinal);
        var close = measure.AsSpan().LastIndexOf(')');
        return close > open ? measure.Substring(open + 1, close - open - 1).Trim() : measure;
    }

    private static bool Has(IDataContainer container, string column) =>
        container.Schema.Fields.Any(field => string.Equals(field.Name, column, StringComparison.OrdinalIgnoreCase));

    private static bool IsPrivileged(IDataContainer container, string column) =>
        container.Schema.Fields.Any(field => string.Equals(field.Name, column, StringComparison.OrdinalIgnoreCase)
            && string.Equals(field.Role.Name, DatumTypes.Privileged.Name, StringComparison.Ordinal));
}
