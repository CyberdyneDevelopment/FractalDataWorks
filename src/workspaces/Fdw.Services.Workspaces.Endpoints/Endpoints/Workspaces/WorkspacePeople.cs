using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Users;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>The names of the people of a workspace and of the requests to join it (FDW-10585, FDW-10655).</summary>
internal static class WorkspacePeople
{
    /// <summary>Fills the names in the detail of a workspace.</summary>
    /// <param name="detail">The detail, with its owner and members.</param>
    /// <param name="users">The users.</param>
    /// <param name="roles">The roles.</param>
    /// <param name="gateways">The configuration gateways, whose key limit bounds one read.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>Success, with null for a name that was not found; the failure of a read that failed.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> Fill(
        WorkspaceDetailResponse detail,
        IUserConfigurationProvider users,
        IRoleConfigurationProvider roles,
        IConfigurationGatewayProvider gateways,
        CancellationToken cancellationToken)
    {
        var names = await Read(
            [detail.OwnerUserId, .. detail.Members.Where(member => !WorkspaceSubjectNames.IsRole(member.SubjectType)).Select(member => member.SubjectId)],
            [.. detail.Members.Where(member => WorkspaceSubjectNames.IsRole(member.SubjectType)).Select(member => member.SubjectId)],
            users, roles, gateways, cancellationToken).ConfigureAwait(false);
        if (!names.HasSucceeded(out var namesValue)) return names.PassUp();

        detail.OwnerName = namesValue!.OfUser(detail.OwnerUserId);
        foreach (var member in detail.Members)
            member.Name = namesValue.OfSubject(member.SubjectType, member.SubjectId);

        return Result.Succeeded();
    }

    /// <summary>Reads the names in requests to join (FDW-10655).</summary>
    /// <param name="requests">The requests.</param>
    /// <param name="reviewer">The user who reviews them now; null when nobody does.</param>
    /// <param name="users">The users.</param>
    /// <param name="roles">The roles.</param>
    /// <param name="gateways">The configuration gateways, whose key limit bounds one read.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>The names of who asked, whom each request is for and who reviewed it; the failure of a read that failed.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static Task<Result<WorkspaceSubjectNames>> OfRequests(
        IReadOnlyCollection<WorkspaceMembershipRequestConfiguration> requests,
        Guid? reviewer,
        IUserConfigurationProvider users,
        IRoleConfigurationProvider roles,
        IConfigurationGatewayProvider gateways,
        CancellationToken cancellationToken)
        => Read(
            [
                .. requests.Select(request => request.RequestedByUserId),
                .. requests.Where(request => !WorkspaceSubjectNames.IsRole(request.SubjectType)).Select(request => request.SubjectId),
                .. requests.Select(request => request.ReviewedByUserId).Append(reviewer).OfType<Guid>(),
            ],
            [.. requests.Where(request => WorkspaceSubjectNames.IsRole(request.SubjectType)).Select(request => request.SubjectId)],
            users, roles, gateways, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<WorkspaceSubjectNames>> Read(
        IReadOnlyCollection<Guid> userIds,
        IReadOnlyCollection<Guid> roleIds,
        IUserConfigurationProvider users,
        IRoleConfigurationProvider roles,
        IConfigurationGatewayProvider gateways,
        CancellationToken cancellationToken)
    {
        var people = await Names(users, userIds, gateways.KeyChunkSize, cancellationToken).ConfigureAwait(false);
        if (!people.HasSucceeded(out var peopleValue)) return people.PassUp<WorkspaceSubjectNames>();

        var groups = await Names(roles, roleIds, gateways.KeyChunkSize, cancellationToken).ConfigureAwait(false);
        return groups.HasSucceeded(out var groupsValue)
            ? Result<WorkspaceSubjectNames>.Succeeded(new WorkspaceSubjectNames(peopleValue!, groupsValue!))
            : groups.PassUp<WorkspaceSubjectNames>();
    }

    // One query for each full chunk of ids. A record with an empty name is left out, so its name is null.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<Dictionary<Guid, string>>> Names<TDomain>(
        IDomainRecordProvider<TDomain> records, IReadOnlyCollection<Guid> ids, int chunkSize, CancellationToken cancellationToken)
        where TDomain : class, IDomainConfiguration
    {
        var names = new Dictionary<Guid, string>();
        foreach (var chunk in ids.Distinct().Chunk(chunkSize))
        {
            var read = await records.Get(chunk, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue)) return read.PassUp<Dictionary<Guid, string>>();

            foreach (var record in readValue!.Where(record => !string.IsNullOrEmpty(record.Name)))
                names[record.Id] = record.Name;
        }

        return Result<Dictionary<Guid, string>>.Succeeded(names);
    }
}
