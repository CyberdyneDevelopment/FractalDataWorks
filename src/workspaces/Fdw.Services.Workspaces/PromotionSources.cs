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
    public async Task<IGenericResult<IReadOnlyList<PromotionHop>>> Hops(
        IWorkspaceImplementationConfiguration workspace, string resourceType, Guid resourceId, CancellationToken cancellationToken = default)
    {
        PromotionReadLog.ReadingHops(_logger, resourceType, resourceId.ToString("D", CultureInfo.InvariantCulture), workspace.Name);

        var rows = await _records.Of(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
        if (rows.IsFailure) return rows.ToNewResult<IReadOnlyList<PromotionHop>>();

        var hops = new List<PromotionHop>();
        var passed = new HashSet<Guid> { workspace.Id };
        var newest = Newest(rows.Value!).ToList();
        var current = workspace.Id;
        while (newest.FirstOrDefault(row => row.ToWorkspaceId == current) is { } row)
        {
            if (!passed.Add(row.FromWorkspaceId))
            {
                return GenericResult<IReadOnlyList<PromotionHop>>.Failure(
                    WorkspacesResultCodes.ByName("PromotionHistoryCycle"), _logger,
                    ResultDetails.Create("kind", resourceType, "id", resourceId.ToString("D", CultureInfo.InvariantCulture), "workspace", workspace.Name));
            }

            hops.Add(new PromotionHop(row.FromWorkspaceId, row.ToWorkspaceId, row.ResourceType, row.ResourceId, row.PromotedByUserId, row.PromotedAt));
            current = row.FromWorkspaceId;
        }

        PromotionReadLog.HopsRead(_logger, resourceType, resourceId.ToString("D", CultureInfo.InvariantCulture), hops.Count);
        return GenericResult<IReadOnlyList<PromotionHop>>.Success(hops);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<IWorkspaceImplementationConfiguration>>> ViewableSources(
        IWorkspaceImplementationConfiguration workspace, string resourceType, Guid resourceId, CancellationToken cancellationToken = default)
    {
        var hops = await Hops(workspace, resourceType, resourceId, cancellationToken).ConfigureAwait(false);
        if (hops.IsFailure) return hops.ToNewResult<IReadOnlyList<IWorkspaceImplementationConfiguration>>();

        var viewable = await Viewable(hops.Value!.Select(hop => hop.FromWorkspaceId), Subject(resourceType, resourceId), cancellationToken).ConfigureAwait(false);
        if (viewable.IsFailure) return viewable.ToNewResult<IReadOnlyList<IWorkspaceImplementationConfiguration>>();

        // Newest first, as the hops are: a source that was left out has no entry.
        return GenericResult<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Success(
            [.. hops.Value!.Where(hop => viewable.Value!.ContainsKey(hop.FromWorkspaceId)).Select(hop => viewable.Value![hop.FromWorkspaceId])]);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<WorkspacePromotedFrom?>> PromotedFrom(string resourceType, Guid resourceId, CancellationToken cancellationToken = default)
    {
        var rows = await _records.Of(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
        if (rows.IsFailure) return rows.ToNewResult<WorkspacePromotedFrom?>();

        if (rows.Value!.Count == 0)
        {
            PromotionReadLog.NeverPromoted(_logger, resourceType, resourceId.ToString("D", CultureInfo.InvariantCulture));
            return GenericResult<WorkspacePromotedFrom?>.Success(null);
        }

        var described = await Describe([Newest(rows.Value).First()], Subject(resourceType, resourceId), cancellationToken).ConfigureAwait(false);
        return described.IsFailure
            ? described.ToNewResult<WorkspacePromotedFrom?>()
            : GenericResult<WorkspacePromotedFrom?>.Success(described.Value![0]);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyDictionary<(string ResourceType, Guid ResourceId), WorkspacePromotedFrom>>> PromotedFromIn(
        IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default)
    {
        var rows = await _records.Into(workspace.Id, cancellationToken).ConfigureAwait(false);
        if (rows.IsFailure) return rows.ToNewResult<IReadOnlyDictionary<(string ResourceType, Guid ResourceId), WorkspacePromotedFrom>>();

        // Newest first: the first row of a thing is where it came from last.
        var newest = Newest(rows.Value!).GroupBy(row => (row.ResourceType, row.ResourceId)).Select(group => group.First()).ToList();
        var described = await Describe(newest, $"the resources of workspace '{workspace.Name}'", cancellationToken).ConfigureAwait(false);
        if (described.IsFailure) return described.ToNewResult<IReadOnlyDictionary<(string ResourceType, Guid ResourceId), WorkspacePromotedFrom>>();

        return GenericResult<IReadOnlyDictionary<(string ResourceType, Guid ResourceId), WorkspacePromotedFrom>>.Success(
            newest.Select((row, index) => (row.ResourceType, row.ResourceId, From: described.Value![index]))
                .ToDictionary(entry => (entry.ResourceType, entry.ResourceId), entry => entry.From));
    }

    // Newest first, and one instant (a set promoted in one unit) by Id, greatest first, so which row is the newest never depends on the order a read gave them in.
    private static IEnumerable<WorkspacePromotionRecord> Newest(IEnumerable<WorkspacePromotionRecord> rows) =>
        rows.OrderByDescending(row => row.PromotedAt).ThenByDescending(row => row.Id);

    private static string Subject(string resourceType, Guid resourceId) => $"{resourceType} '{resourceId.ToString("D", CultureInfo.InvariantCulture)}'";

    // Each row's answer, in the rows' order: the source, who promoted it and when are given only when the caller may view the source, and who promoted it is resolved once per person.
    private async Task<IGenericResult<IReadOnlyList<WorkspacePromotedFrom>>> Describe(
        IReadOnlyList<WorkspacePromotionRecord> rows, string subject, CancellationToken cancellationToken)
    {
        var viewable = await Viewable(rows.Select(row => row.FromWorkspaceId), subject, cancellationToken).ConfigureAwait(false);
        if (viewable.IsFailure) return viewable.ToNewResult<IReadOnlyList<WorkspacePromotedFrom>>();

        var names = new Dictionary<Guid, string?>();
        foreach (var userId in rows.Where(row => viewable.Value!.ContainsKey(row.FromWorkspaceId)).Select(row => row.PromotedByUserId).Distinct())
        {
            var user = await _users.Get(userId, cancellationToken).ConfigureAwait(false);

            // A read that failed ends this read as it was given: an unreadable user store is not a departed account. Only a read that succeeded and found no user,
            // or a blank name, gives null (never empty, as a note's author), so a departed account stays distinguishable from a blank name.
            if (user.IsFailure) return user.ToNewResult<IReadOnlyList<WorkspacePromotedFrom>>();

            names[userId] = user.Value is { Name.Length: > 0 } found ? found.Name : null;
        }

        // A source the caller may not view says only that the thing was promoted: no workspace, no person and no time, and nobody is looked up for it.
        return GenericResult<IReadOnlyList<WorkspacePromotedFrom>>.Success([.. rows.Select(row =>
            viewable.Value!.TryGetValue(row.FromWorkspaceId, out var source)
                ? new WorkspacePromotedFrom(source.Id, source.Name, row.PromotedByUserId, names[row.PromotedByUserId], row.PromotedAt)
                : WorkspacePromotedFrom.Hidden)]);
    }

    // The workspaces among these the caller may view, by Id, read together. An absent one, and one a hiding refusal turns away, is left out and logged; any
    // other failure ends the read as it was given.
    private async Task<IGenericResult<IReadOnlyDictionary<Guid, IWorkspaceImplementationConfiguration>>> Viewable(
        IEnumerable<Guid> sourceIds, string subject, CancellationToken cancellationToken)
    {
        var ids = sourceIds.Distinct().ToList();
        var read = await _workspaces.Get(ids, ConfigurationLevels.Children, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure) return read.ToNewResult<IReadOnlyDictionary<Guid, IWorkspaceImplementationConfiguration>>();

        var viewable = new Dictionary<Guid, IWorkspaceImplementationConfiguration>();
        foreach (var source in read.Value!)
        {
            var permitted = await _access.MayView(source, cancellationToken).ConfigureAwait(false);
            if (permitted.IsSuccess)
            {
                viewable[source.Id] = source;
                continue;
            }

            if (!WorkspaceAccessRefusals.Hides(permitted))
                return permitted.ToNewResult<IReadOnlyDictionary<Guid, IWorkspaceImplementationConfiguration>>();

            PromotionReadLog.SourceLeftOut(_logger, source.Name, subject);
        }

        return GenericResult<IReadOnlyDictionary<Guid, IWorkspaceImplementationConfiguration>>.Success(viewable);
    }
}
