using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Users;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Promotions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Reads where a promoted thing came from, from the promotion record, and tells the caller only what they may view (FDW-8984).
/// </summary>
/// <remarks>
/// <para>
/// The record is read by the thing (<see cref="IWorkspacePromotionRecords.Of"/>) or by the workspace it went into (<see cref="IWorkspacePromotionRecords.Into"/>),
/// never workspace by workspace. A thing's hops are read from its own rows: the newest row into the workspace it is in, then the newest row into the workspace
/// that row came from, until none. A row that leads back to a workspace already passed is a fault in the record and fails the read.
/// </para>
/// <para>
/// Source workspaces are read together with <see cref="IWorkspaceConfigurationProvider.Get(IReadOnlyCollection{Guid}, int, ConfigurationReadOptions, CancellationToken)"/>, as the caller. One that comes back absent or that
/// <see cref="IWorkspaceAccessPolicy.MayView"/> refuses with a hiding refusal is left out and is not said to exist; a decision that cannot be made is passed
/// up as it was given, never read as a refusal. The cost is one view decision per source workspace and one user read per person who promoted, in sequence.
/// </para>
/// </remarks>
public sealed class PromotionSources : IPromotionSources
{
    private readonly IWorkspacePromotionRecords _records;
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IWorkspaceAccessPolicy _access;
    private readonly IUserConfigurationProvider _users;
    private readonly ILogger<PromotionSources> _logger;

    /// <summary>Initializes a new instance of the <see cref="PromotionSources"/> class.</summary>
    /// <param name="records">Reads the promotion record.</param>
    /// <param name="workspaces">Reads the source workspaces together, as the caller.</param>
    /// <param name="access">Decides whether the caller may view a source workspace.</param>
    /// <param name="users">Resolves who promoted a thing.</param>
    /// <param name="logger">The logger.</param>
    public PromotionSources(
        IWorkspacePromotionRecords records,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IUserConfigurationProvider users,
        ILogger<PromotionSources>? logger = null)
    {
        _records = records;
        _workspaces = workspaces;
        _access = access;
        _users = users;
        _logger = logger ?? NullLogger<PromotionSources>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<PromotionHop>>> Hops(
        IWorkspaceImplementationConfiguration workspace, string resourceType, Guid resourceId, CancellationToken cancellationToken = default)
    {
        PromotionReadLog<PromotionSources>.ReadingHops(_logger, resourceType, resourceId.ToString("D", CultureInfo.InvariantCulture), workspace.Name);

        var rows = await _records.Of(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null) return rows.PassUp<IReadOnlyList<PromotionHop>>();

        var hops = new List<PromotionHop>();
        var passed = new HashSet<Guid> { workspace.Id };
        var newest = Newest(rowsValue).ToList();
        var current = workspace.Id;
        while (newest.FirstOrDefault(row => row.ToWorkspaceId == current) is { } row)
        {
            if (!passed.Add(row.FromWorkspaceId))
            {
                return Failure.From(
                    WorkspacesResultCodes.ByName("PromotionHistoryCycle"), _logger,
                    ResultDetails.Create("kind", resourceType, "id", resourceId.ToString("D", CultureInfo.InvariantCulture), "workspace", workspace.Name));
            }

            hops.Add(new PromotionHop(row.FromWorkspaceId, row.ToWorkspaceId, row.ResourceType, row.ResourceId, row.PromotedByUserId, row.PromotedAt));
            current = row.FromWorkspaceId;
        }

        PromotionReadLog<PromotionSources>.HopsRead(_logger, resourceType, resourceId.ToString("D", CultureInfo.InvariantCulture), hops.Count);
        return Result<IReadOnlyList<PromotionHop>>.Succeeded(hops);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>> ViewableSources(
        IWorkspaceImplementationConfiguration workspace, string resourceType, Guid resourceId, CancellationToken cancellationToken = default)
    {
        var hops = await Hops(workspace, resourceType, resourceId, cancellationToken).ConfigureAwait(false);
        if (!hops.HasSucceeded(out var hopsValue) || hopsValue is null) return hops.PassUp<IReadOnlyList<IWorkspaceImplementationConfiguration>>();

        var viewable = await Viewable(hopsValue.Select(hop => hop.FromWorkspaceId), Subject(resourceType, resourceId), cancellationToken).ConfigureAwait(false);
        if (!viewable.HasSucceeded(out var viewableValue) || viewableValue is null) return viewable.PassUp<IReadOnlyList<IWorkspaceImplementationConfiguration>>();

        // Newest first, as the hops are: a source that was left out has no entry.
        return Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Succeeded(
            [.. hopsValue.Where(hop => viewableValue.ContainsKey(hop.FromWorkspaceId)).Select(hop => viewableValue[hop.FromWorkspaceId])]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WorkspacePromotedFrom?>> PromotedFrom(string resourceType, Guid resourceId, CancellationToken cancellationToken = default)
    {
        var rows = await _records.Of(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null) return rows.PassUp<WorkspacePromotedFrom?>();

        if (rowsValue.Count == 0)
        {
            PromotionReadLog<PromotionSources>.NeverPromoted(_logger, resourceType, resourceId.ToString("D", CultureInfo.InvariantCulture));
            return Result<WorkspacePromotedFrom?>.NoValue();
        }

        var described = await Describe([Newest(rowsValue).First()], Subject(resourceType, resourceId), cancellationToken).ConfigureAwait(false);
        return !described.HasSucceeded(out var describedValue) || describedValue is null
            ? described.PassUp<WorkspacePromotedFrom?>()
            : Result<WorkspacePromotedFrom?>.Succeeded(describedValue[0]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<(string ResourceType, Guid ResourceId), WorkspacePromotedFrom>>> PromotedFromIn(
        IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default)
    {
        var rows = await _records.Into(workspace.Id, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null) return rows.PassUp<IReadOnlyDictionary<(string ResourceType, Guid ResourceId), WorkspacePromotedFrom>>();

        // Newest first: the first row of a thing is where it came from last.
        var newest = Newest(rowsValue).GroupBy(row => (row.ResourceType, row.ResourceId)).Select(group => group.First()).ToList();
        var described = await Describe(newest, $"the resources of workspace '{workspace.Name}'", cancellationToken).ConfigureAwait(false);
        if (!described.HasSucceeded(out var describedValue) || describedValue is null) return described.PassUp<IReadOnlyDictionary<(string ResourceType, Guid ResourceId), WorkspacePromotedFrom>>();

        return Result<IReadOnlyDictionary<(string ResourceType, Guid ResourceId), WorkspacePromotedFrom>>.Succeeded(
            newest.Select((row, index) => (row.ResourceType, row.ResourceId, From: describedValue[index]))
                .ToDictionary(entry => (entry.ResourceType, entry.ResourceId), entry => entry.From));
    }

    // Newest first, and one instant (a set promoted in one unit) by Id, greatest first, so which row is the newest never depends on the order a read gave them in.
    private static IEnumerable<WorkspacePromotionRecord> Newest(IEnumerable<WorkspacePromotionRecord> rows) =>
        rows.OrderByDescending(row => row.PromotedAt).ThenByDescending(row => row.Id);

    private static string Subject(string resourceType, Guid resourceId) => $"{resourceType} '{resourceId.ToString("D", CultureInfo.InvariantCulture)}'";

    // Each row's answer, in the rows' order: the source, who promoted it and when are given only when the caller may view the source, and who promoted it is resolved once per person.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<WorkspacePromotedFrom>>> Describe(
        IReadOnlyList<WorkspacePromotionRecord> rows, string subject, CancellationToken cancellationToken)
    {
        var viewable = await Viewable(rows.Select(row => row.FromWorkspaceId), subject, cancellationToken).ConfigureAwait(false);
        if (!viewable.HasSucceeded(out var viewableValue) || viewableValue is null) return viewable.PassUp<IReadOnlyList<WorkspacePromotedFrom>>();

        var names = new Dictionary<Guid, string?>();
        foreach (var userId in rows.Where(row => viewableValue.ContainsKey(row.FromWorkspaceId)).Select(row => row.PromotedByUserId).Distinct())
        {
            var user = await _users.Get(userId, cancellationToken).ConfigureAwait(false);

            // A read that failed ends this read as it was given: an unreadable user store is not a departed account. Only a read that succeeded and found no user,
            // or a blank name, gives null (never empty, as a note's author), so a departed account stays distinguishable from a blank name.
            if (!user.HasSucceeded(out var userValue)) return user.PassUp<IReadOnlyList<WorkspacePromotedFrom>>();

            names[userId] = userValue is { Name.Length: > 0 } found ? found.Name : null;
        }

        // A source the caller may not view says only that the thing was promoted: no workspace, no person and no time, and nobody is looked up for it.
        return Result<IReadOnlyList<WorkspacePromotedFrom>>.Succeeded([.. rows.Select(row =>
            viewableValue.TryGetValue(row.FromWorkspaceId, out var source)
                ? new WorkspacePromotedFrom(source.Id, source.Name, row.PromotedByUserId, names[row.PromotedByUserId], row.PromotedAt)
                : WorkspacePromotedFrom.Hidden)]);
    }

    // The workspaces among these the caller may view, by Id, read together. An absent one, and one a hiding refusal turns away, is left out and logged; any
    // other failure ends the read as it was given.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyDictionary<Guid, IWorkspaceImplementationConfiguration>>> Viewable(
        IEnumerable<Guid> sourceIds, string subject, CancellationToken cancellationToken)
    {
        var ids = sourceIds.Distinct().ToList();
        var read = await _workspaces.Get(ids, ConfigurationLevels.Children, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is null) return read.PassUp<IReadOnlyDictionary<Guid, IWorkspaceImplementationConfiguration>>();

        var viewable = new Dictionary<Guid, IWorkspaceImplementationConfiguration>();
        foreach (var source in readValue)

        {
            var permitted = await _access.MayView(source, cancellationToken).ConfigureAwait(false);
            if (permitted.IsSuccess)
            {
                viewable[source.Id] = source;
                continue;
            }

            if (!WorkspaceAccessRefusals.Hides(permitted))
                return permitted.PassUp<IReadOnlyDictionary<Guid, IWorkspaceImplementationConfiguration>>();

            PromotionReadLog<PromotionSources>.SourceLeftOut(_logger, source.Name, subject);
        }

        return Result<IReadOnlyDictionary<Guid, IWorkspaceImplementationConfiguration>>.Succeeded(viewable);
    }
}
