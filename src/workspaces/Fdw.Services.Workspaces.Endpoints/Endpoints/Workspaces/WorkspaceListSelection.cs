using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>
/// The page of the workspaces a list request selects, counted among those the caller may view (FDW-8146, FDW-8294).
/// </summary>
/// <remarks>
/// <para>
/// The ids the query selects are read first, from the workspace domain table alone. Access is decided on them: the owner, visibility and members of each are
/// read with the set read, which composes no workspace that has no implementation row. Only the page of the workspaces the caller may view is then composed
/// whole, so a workspace the caller may not view, or one on another page, is never composed and cannot fail the request.
/// </para>
/// <para>
/// A selected workspace with no implementation row has no owner, members or visibility: the caller views it only through a permission, which the access
/// policy decides from its id. Its organization cannot be read, so it is kept whatever organization the request asks for. On the page it fails that page
/// (SERVICES-91006, the member page read); a row deleted meanwhile is left out of the page and of the total.
/// </para>
/// <para>
/// A selected workspace of a type this host does not have is left out of the page and of the total, whoever asks: nothing of it can be read, so nobody is told of it here.
/// The provider logs each one it leaves out, with the type its row names.
/// </para>
/// </remarks>
public sealed class WorkspaceListSelection
{
    // The take that reads every selected id: the largest a domain provider accepts.
    private const int EveryMatch = int.MaxValue - 1;

    private readonly IWorkspaceConfigurationProvider _provider;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly Func<IWorkspaceImplementationConfiguration, CancellationToken, ValueTask<Result<bool>>> _admits;
    private readonly ILogger<WorkspaceListSelection> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceListSelection"/> class.</summary>
    /// <param name="provider">Reads the workspaces' ids, their access data and the page.</param>
    /// <param name="access">Decides whether the caller may view a workspace that has no implementation row.</param>
    /// <param name="admits">The list's own admission of a workspace it has read: the organization it asks for, then whether the caller may view it.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceListSelection(
        IWorkspaceConfigurationProvider provider,
        IWorkspaceAccessPolicy access,
        Func<IWorkspaceImplementationConfiguration, CancellationToken, ValueTask<Result<bool>>> admits,
        ILogger<WorkspaceListSelection>? logger = null)
    {
        _provider = provider;
        _access = access;
        _admits = admits;
        _logger = logger ?? NullLogger<WorkspaceListSelection>.Instance;
    }

    /// <summary>Reads one page of the workspaces the filter and search select that the caller may view.</summary>
    /// <param name="filter">The selection the request states (its ids), or <see langword="null"/>.</param>
    /// <param name="search">The search the request states, or <see langword="null"/>.</param>
    /// <param name="skip">How many viewable workspaces precede the page.</param>
    /// <param name="take">How many the page holds at most.</param>
    /// <param name="includeTotal">Whether the page carries how many viewable workspaces are selected in all.</param>
    /// <param name="levels">How many levels of children the page's workspaces are read with.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The page, or the failure of a read, of an access decision or of the page's composition.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ConfigurationPage<IWorkspaceImplementationConfiguration>>> Page(
        IFilterExpression? filter, DomainSearch? search, int skip, int take, bool includeTotal, int levels, CancellationToken ct = default)
    {
        var viewable = await Viewable(filter, search, ct).ConfigureAwait(false);
        if (!viewable.HasSucceeded(out var viewableValue) || viewableValue is not { } ids) return viewable.PassUp<ConfigurationPage<IWorkspaceImplementationConfiguration>>();

        var window = ids.Skip(skip).Take(take).ToList();
        var shown = await Composed(window, levels, ct).ConfigureAwait(false);
        if (!shown.HasSucceeded(out var shownValue) || shownValue is not { } read) return shown.PassUp<ConfigurationPage<IWorkspaceImplementationConfiguration>>();

        // A workspace deleted since it was selected is not in the page's read, and is not counted.
        int? total = includeTotal ? ids.Count - (window.Count - read.Count) : null;
        return Result<ConfigurationPage<IWorkspaceImplementationConfiguration>>.Succeeded(new ConfigurationPage<IWorkspaceImplementationConfiguration>(
            skip, take, skip + window.Count < ids.Count, _ => read.ToAsyncEnumerable(), total));
    }

    // The ids of the selected workspaces the caller may view, in the list's order (name).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<Guid>>> Viewable(IFilterExpression? filter, DomainSearch? search, CancellationToken ct)
    {
        var selected = await Selected(filter, search, ct).ConfigureAwait(false);
        if (!selected.HasSucceeded(out var selectedValue) || selectedValue is not { } rows) return selected.PassUp<List<Guid>>();

        var access = await _provider.Get([.. rows.Select(row => row.Id)], ConfigurationLevels.Children, ConfigurationReadOptions.WithoutFilledMembers, ct)
            .ConfigureAwait(false);
        if (!access.HasSucceeded(out var accessValue) || accessValue is not { } read) return access.PassUp<List<Guid>>();

        var byId = read.ToDictionary(workspace => workspace.Id);
        var viewable = new List<Guid>();
        foreach (var row in rows)
        {
            var admitted = byId.TryGetValue(row.Id, out var workspace)
                ? await _admits(workspace, ct).ConfigureAwait(false)
                : await ViewedWithoutImplementation(row, ct).ConfigureAwait(false);
            if (!admitted.HasSucceeded(out var admittedValue)) return admitted.PassUp<List<Guid>>();
            if (admittedValue) viewable.Add(row.Id);
        }

        WorkspacesAnswerLog<WorkspaceListSelection>.WorkspaceListSelected(_logger, rows.Count, rows.Count - byId.Count, viewable.Count);
        return Result<List<Guid>>.Succeeded(viewable);
    }

    // The selected domain rows, every one in the list's order: one query on the workspace domain table, which composes nothing.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<DomainConfiguration>>> Selected(IFilterExpression? filter, DomainSearch? search, CancellationToken ct)
    {
        var page = await _provider.Get(new DomainQuery(filter, null, 0, EveryMatch, false, search), ct).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue) || pageValue is not { } rows) return page.PassUp<List<DomainConfiguration>>();

        var selected = new List<DomainConfiguration>();
        await foreach (var row in rows.Items.WithCancellation(ct).ConfigureAwait(false))
            selected.Add(row);

        return !rows.Outcome.IsSuccess ? rows.Outcome.PassUp<List<DomainConfiguration>>() : Result<List<DomainConfiguration>>.Succeeded(selected);
    }

    // A workspace with no implementation row has no owner, members or visibility, so the policy decides from its id and name alone, which only a permission
    // can grant. A decision that could not be made ends the request; it is never answered as a shorter list.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> ViewedWithoutImplementation(DomainConfiguration row, CancellationToken ct)
    {
        var views = await _access.MayView(new WorkspaceConfiguration { Id = row.Id, Name = row.Name }, ct).ConfigureAwait(false);
        if (views.IsCancelled) return views.PassUp<bool>();
        if (views.IsSuccess) return Result<bool>.Succeeded(true);

        return WorkspaceAccessRefusals.IsRefusal(views) ? Result<bool>.Succeeded(false) : views.PassUp<bool>();
    }

    // The page's workspaces, composed whole in the list's order: one with no implementation row fails the page (91006), one deleted meanwhile is left out.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<IWorkspaceImplementationConfiguration>>> Composed(List<Guid> window, int levels, CancellationToken ct)
    {
        if (window.Count == 0) return Result<List<IWorkspaceImplementationConfiguration>>.Succeeded([]);

        var inWindow = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = nameof(DomainConfiguration.Id),
                Operator = FilterOperators.ByName("In"),
                Value = window.Cast<object?>().ToList(),
            },
        };
        var page = await _provider.Get(new DomainQuery(inWindow, null, 0, window.Count, false, null), levels, ConfigurationReadOptions.Whole, ct)
            .ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue) || pageValue is not { } shown) return page.PassUp<List<IWorkspaceImplementationConfiguration>>();

        var read = new List<IWorkspaceImplementationConfiguration>();
        await foreach (var workspace in shown.Items.WithCancellation(ct).ConfigureAwait(false))
            read.Add(workspace);

        return !shown.Outcome.IsSuccess
            ? shown.Outcome.PassUp<List<IWorkspaceImplementationConfiguration>>()
            : Result<List<IWorkspaceImplementationConfiguration>>.Succeeded(read);
    }
}
