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
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Fills the names of a workspace's owner and members (FDW-10585).</summary>
internal static class WorkspacePeople
{
    /// <summary>Fills the names in the detail of a workspace.</summary>
    /// <param name="detail">The detail, with its owner and members.</param>
    /// <param name="users">The users.</param>
    /// <param name="roles">The roles.</param>
    /// <param name="gateways">The configuration gateways, whose key limit bounds one read.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>Success, with null for a name that was not found; the failure of a read that failed.</returns>
    internal static async Task<IGenericResult> Fill(
        WorkspaceDetailResponse detail,
        IUserConfigurationProvider users,
        IRoleConfigurationProvider roles,
        IConfigurationGatewayProvider gateways,
        CancellationToken cancellationToken)
    {
        var people = await Names(
            users, [detail.OwnerUserId, .. SubjectsOf(detail, WorkspaceSubjectTypes.User)], gateways.KeyChunkSize, cancellationToken).ConfigureAwait(false);
        if (people.IsFailure) return people;

        var groups = await Names(roles, [.. SubjectsOf(detail, WorkspaceSubjectTypes.Role)], gateways.KeyChunkSize, cancellationToken).ConfigureAwait(false);
        if (groups.IsFailure) return groups;

        detail.OwnerName = people.Value!.GetValueOrDefault(detail.OwnerUserId);
        foreach (var member in detail.Members)
            member.Name = (Is(member, WorkspaceSubjectTypes.Role) ? groups.Value! : people.Value!).GetValueOrDefault(member.SubjectId);

        return GenericResult.Success();
    }

    private static bool Is(WorkspaceMemberDto member, IWorkspaceSubjectType type) => ReferenceEquals(WorkspaceSubjectTypes.ByName(member.SubjectType), type);

    private static IEnumerable<Guid> SubjectsOf(WorkspaceDetailResponse detail, IWorkspaceSubjectType type)
        => detail.Members.Where(member => Is(member, type)).Select(member => member.SubjectId);

    // One query for each full chunk of ids. A record with an empty name is left out, so its name is null.
    private static async Task<IGenericResult<Dictionary<Guid, string>>> Names<TDomain>(
        IDomainRecordProvider<TDomain> records, IReadOnlyCollection<Guid> ids, int chunkSize, CancellationToken cancellationToken)
        where TDomain : class, IDomainConfiguration
    {
        var names = new Dictionary<Guid, string>();
        foreach (var chunk in ids.Distinct().Chunk(chunkSize))
        {
            var read = await records.Get(chunk, cancellationToken).ConfigureAwait(false);
            if (read.IsFailure) return read.ToNewResult<Dictionary<Guid, string>>();

            foreach (var record in read.Value!.Where(record => !string.IsNullOrEmpty(record.Name)))
                names[record.Id] = record.Name;
        }

        return GenericResult<Dictionary<Guid, string>>.Success(names);
    }
}
