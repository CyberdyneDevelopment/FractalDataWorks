using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Results;
using Fdw.Tds.Endpoints;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Tds;

/// <summary>
/// Presents the workspaces the caller may read as SQL Server schemas, and the data sets attached to each as
/// the tables in it.
/// </summary>
/// <remarks>
/// <para>
/// Everything is read as the caller, through <see cref="IWorkspaceReadService"/>: the same service the HTTP
/// query route uses, so a workspace the caller may not read and a data set not attached to it are absent
/// here exactly as they answer 404 there. A table's rows come from the "Main" data gateway against the data
/// set the workspace executes — the variation when it attaches one — as the HTTP route reads them.
/// </para>
/// <para>
/// A column is a current, undeleted field, in the field's own order. A calculated field is a column that
/// cannot be filtered or sorted in the store, because its value exists only after the rows are read.
/// A table pages in the store only when its kind does and it aggregates nothing, which is when the HTTP
/// route accepts paging.
/// </para>
/// <para>
/// A view that stores a filter, or sits under one that does, is not offered (FDW-1032). The HTTP route narrows its
/// rows by those filters; this endpoint runs the table's rows as the statement asks and cannot yet, so offering the
/// view would show rows the view exists to hide. It is absent from the table list and refused by name until the
/// filters can be applied here.
/// </para>
/// </remarks>
public sealed class WorkspaceTdsEndpoint : TdsEndpointBase
{
    private const string GatewayName = "Main";

    private readonly IWorkspaceReadService _workspaces;
    private readonly IDataGatewayProvider _dataGateways;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceTdsEndpoint"/> class.</summary>
    /// <param name="workspaces">Reads workspaces and their data sets as the caller.</param>
    /// <param name="dataGateways">Provides the data gateway rows are read through.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceTdsEndpoint(IWorkspaceReadService workspaces, IDataGatewayProvider dataGateways, ILogger<WorkspaceTdsEndpoint>? logger)
        : base(logger)
    {
        _workspaces = workspaces;
        _dataGateways = dataGateways;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IReadOnlyList<string>>> Schemas(CancellationToken cancellationToken = default)
    {
        var readable = await _workspaces.Readable(cancellationToken).ConfigureAwait(false);
        return !readable.HasSucceeded(out var readableValue)
            ? readable.PassUp<IReadOnlyList<string>>()
            : Result<IReadOnlyList<string>>.Succeeded([.. readableValue!.Select(d => d.Name)]);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IReadOnlyList<SqlTable>>> Tables(string schema, CancellationToken cancellationToken = default)
    {
        var workspace = await _workspaces.Readable(schema, cancellationToken).ConfigureAwait(false);
        if (!workspace.HasSucceeded(out var workspaceValue))
            return workspace.PassUp<IReadOnlyList<SqlTable>>();

        var attached = await _workspaces.DataSets(workspaceValue!, cancellationToken).ConfigureAwait(false);
        return !attached.HasSucceeded(out var attachedValue)
            ? attached.PassUp<IReadOnlyList<SqlTable>>()
            : Result<IReadOnlyList<SqlTable>>.Succeeded([.. attachedValue!.Where(d => d.ViewFilters.Count == 0).Select(d => Table(workspaceValue!.Name, d))]);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<SqlTable>> Table(string schema, string name, CancellationToken cancellationToken = default)
    {
        var attached = await _workspaces.DataSet(schema, name, cancellationToken).ConfigureAwait(false);
        if (!attached.HasSucceeded(out var attachedValue)) return attached.PassUp<SqlTable>();

        return attachedValue!.ViewFilters.Count > 0
            ? DataSetVariationChain.Invalid<SqlTable>(
                Logger, name, "it stores a filter, and the filter cannot be applied over TDS yet, so the view is not offered here")
            : Result<SqlTable>.Succeeded(Table(schema, attachedValue!));
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>>> Rows(
        SqlTable table, QueryCommand<Dictionary<string, object?>> command, CancellationToken cancellationToken = default)
    {
        var rows = await _dataGateways.ByName(GatewayName)
            .Execute<IEnumerable<Dictionary<string, object?>>>(command, new DataSetTarget(table.Target), cancellationToken)
            .ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue))
            return rows.PassUp<IReadOnlyList<IReadOnlyDictionary<string, object?>>>();

        if (rowsValue is null)
        {
            return Failure.From(DataServiceResultCodes.ByName("DataQueryReturnedNoValue"), Logger, ResultDetails.Create("dataSet", table.Target));
        }

        return Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>>.Succeeded(rowsValue.ToList());
    }

    private static SqlTable Table(string schema, ReadableDataSet attached)
    {
        var target = attached.ExecutionTarget;
        // Why only these: a field switched off for filtering (FDW-1048) or computed after the rows are read cannot be
        // filtered on through a SQL client, so it is not a column of the table at all.
        var columns = target.Fields
            .Where(f => f.IsCurrent && !f.IsDeleted && f.IsFilterable && !f.IsCalculated)
            .OrderBy(f => f.Ordinal)
            .Select((f, i) => new SqlTableColumn(
                f.Name, i + 1, DataSetFieldTypes.Resolve(f.TypeName), f.TypeName, f.IsNullable, f.MaxLength, f.IsKey, !f.IsCalculated, f.IsFilterable))
            .ToList();
        var pagesInStore = DataSetTypes.ByName(target.Implementation).PagesInStore && target.AggregatesOrNone().Count == 0;
        return new SqlTable(schema, attached.Name, columns, pagesInStore, target.Name, target.CreateDate.LocalDateTime, target.ModifyDate.LocalDateTime);
    }
}
