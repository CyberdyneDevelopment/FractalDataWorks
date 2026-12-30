using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Schema;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions.Paths;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Decides whether a reader may read a container: the permission the container asks for, the policies of its path and the right to its privileged columns. A data
/// gateway asks it for every read of a data store, and a data set kind for every source it opens (FDW-11100), before the read reaches a connection.
/// </summary>
/// <remarks>
/// <para>
/// A read of several containers (a join, a union, a related rows condition) is judged for each of them, so a container cannot be read by way of another one.
/// </para>
/// <para>
/// A container that states no permission under a path that states no policy is read as before. The explicit system context (the server acting as itself) is admitted. The
/// permission is answered through <see cref="PermissionCoverage"/>, like every other permission check. Every policy that is for the caller's tenant, or for every
/// caller (it states no tenant, or one of the platform's own), has to admit; a policy this host does not have admits nobody.
/// </para>
/// <para>
/// Writes are not judged here: the permission and the policies say who may read. A script a connection runs as it stands names no container, so nothing is judged for it.
/// </para>
/// </remarks>
public static class ContainerReads
{
    /// <summary>Judges whether a reader may run <paramref name="command"/> on <paramref name="container"/>.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="command">The command about to run.</param>
    /// <param name="container">The container it runs on, in the tree of its store.</param>
    /// <param name="reader">Who reads.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Success when the command is no read or the read is admitted, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result Admission<TOwner>(IGenericCommand command, IDataContainer container, ContainerReader reader, ILogger<TOwner> logger)
    {
        if (StatementRefusal(command, logger) is { } statement)
            return Failure.From(statement);

        if (command is not (IQueryCommand or IFindCommand or IVectorizedDataCommand) || reader.Caller is { IsSystemContext: true })
            return Result.Succeeded();

        foreach (var read in Read(command, container))
        {
            var admitted = AdmissionTo(read, reader.Caller, reader.SystemRoles, logger);
            if (!admitted.IsSuccess)
                return admitted;
        }

        if (PrivilegedReads.Refusal(command, container, reader, logger) is { } refusal)
            return Failure.From(refusal);

        return Result.Succeeded();
    }

    /// <summary>Refuses a data set read that states datum types: a data set read does not follow them.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="command">The command about to run on the data set.</param>
    /// <param name="dataSet">The data set's name.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Success, or the refusal.</returns>
    [ReturnsResultCodes(20002)]
    public static Result DataSetAdmission<TOwner>(IGenericCommand command, string dataSet, ILogger<TOwner> logger)
        => command is IQueryCommand query && (query.ReturnedDatumTypes is { Count: > 0 } || query.LeftOutDatumTypes is { Count: > 0 })
            ? Failure.From(DatumTypeStatementLog<TOwner>.DatumTypeStatementOnDataSet(logger, dataSet))
            : Result.Succeeded();

    // Why before the system context is admitted: a statement nothing can answer is refused whoever makes it.
    [ReturnsResultCodes(20001, 21002)]
    internal static IGenericMessage? StatementRefusal<TOwner>(IGenericCommand command, ILogger<TOwner> logger)
    {
        if (command is not IQueryCommand query)
            return null;

        IReadOnlyList<IDatumType> returned = query.ReturnedDatumTypes is { Count: > 0 } stated ? stated : [];
        IReadOnlyList<IDatumType> leftOut = query.LeftOutDatumTypes is { Count: > 0 } left ? left : [];
        if (returned.Count > 0 && leftOut.Count > 0)
            return DatumTypeStatementLog<TOwner>.DatumTypeStatementStatesBoth(logger);

        var unknown = returned.Concat(leftOut)
            .FirstOrDefault(type => !DatumTypes.All().Any(known => string.Equals(known.Name, type.Name, StringComparison.Ordinal)));
        return unknown is null ? null : DatumTypeStatementLog<TOwner>.DatumTypeStatementUnknown(logger, unknown.Name);
    }

    /// <summary>Lists the containers a command reads: the one it runs on first, then every other one it states, in whichever path and store of the connection.</summary>
    /// <param name="command">The command.</param>
    /// <param name="container">The container it runs on, in the tree of its store.</param>
    /// <returns>The containers. One stated without a path is listed for each path that holds its name; the translator refuses such a read when there are two.</returns>
    internal static IReadOnlyList<IDataContainer> Read(IGenericCommand command, IDataContainer container)
    {
        if (command is not IQueryCommand query)
            return [container];

        var others = Others(query)
            .Where(other => !string.IsNullOrWhiteSpace(other.Name)
                && !(string.IsNullOrWhiteSpace(other.Path) && string.Equals(other.Name, container.Name, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (others.Count == 0)
            return [container];

        var store = container.Parent.Store;
        var stores = store is ISiblingDataStores { Siblings: { } siblings } ? siblings.Prepend(store) : [store];
        return
        [
            container,
            .. stores
                .SelectMany(held => held.Paths)
                .SelectMany(path => path.Containers.Where(held => others.Exists(other => IsAt(held.Name, path.Name, other.Name, other.Path)))),
        ];
    }

    /// <summary>Whether a container is the one a command states.</summary>
    /// <param name="name">The container's name.</param>
    /// <param name="path">The name of the container's path.</param>
    /// <param name="statedName">The name the command states.</param>
    /// <param name="statedPath">The path the command states, or <see langword="null"/> for any.</param>
    internal static bool IsAt(string name, string path, string statedName, string? statedPath) =>
        string.Equals(name, statedName, StringComparison.OrdinalIgnoreCase)
        && (string.IsNullOrWhiteSpace(statedPath) || string.Equals(path, statedPath, StringComparison.OrdinalIgnoreCase));

    // The joined, stacked and related containers, each with the path the query states for it: two paths may hold one name (FDW-8945).
    private static IEnumerable<(string Name, string? Path)> Others(IQueryCommand query)
    {
        IReadOnlyList<IJoinExpression> joins = query.Joins is { Count: > 0 } stated ? stated : [];
        IReadOnlyList<IUnionBranch> unions = query.Unions is { Count: > 0 } branches ? branches : [];
        return joins.Select(join => (join.TargetContainerName, join.TargetPathName))
            .Concat(joins
                .Where(join => join.SourceContainerName is { } source
                    && !joins.Any(other => string.Equals(other.TargetContainerName, source, StringComparison.OrdinalIgnoreCase)))
                .Select(join => (join.SourceContainerName!, (string?)null)))
            .Concat(joins.SelectMany(join => Related(join.Gathered?.Filter)))
            .Concat(Related(query.Filter?.Root))
            .Concat(unions.Select(branch => (branch.ContainerName, branch.PathName)));
    }

    private static IEnumerable<(string Name, string? Path)> Related(IFilterNode? node) =>
        node is null ? [] : FilterNodeKinds.RelatedContainers(node).Select(name => (name, (string?)null));

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result AdmissionTo<TOwner>(IDataContainer container, IAuthenticationContext? caller, ISystemRoleConfiguration? systemRoles, ILogger<TOwner> logger)
    {
        if (container.Parent is not IGuardedDataPath path)
            return Result.Succeeded();

        var permission = path.RequiredPermission(container.Name);
        var asksPermission = !string.IsNullOrWhiteSpace(permission);
        if (!asksPermission && path.Policies.Count == 0)
            return Result.Succeeded();

        if (caller is null)
            return Failure.From(ContainerReadLog<TOwner>.ContainerCallerNotIdentified(logger, container.Name));

        if (asksPermission && !PermissionCoverage.Covers(caller.Permissions, permission!))
            return Failure.From(DataGatewayLogger<TOwner>.ContainerAccessDenied(logger, container.Name, permission!));

        return PolicyAdmission(container, path, caller, systemRoles, logger);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Result PolicyAdmission<TOwner>(
        IDataContainer container, IGuardedDataPath path, IAuthenticationContext caller, ISystemRoleConfiguration? systemRoles, ILogger<TOwner> logger)
    {
        // A row stored without a tenant is stamped with one of the platform's own, so a policy of those is for every caller, like one that states none.
        var applying = path.Policies
            .Where(policy => policy.TenantId is not { } tenant || PlatformTenants.Owns(tenant) || tenant == caller.ActiveTenantId)
            .ToList();
        if (applying.Count == 0)
            return Result.Succeeded();

        var request = new RequestContext(
            caller.ActiveTenantId,
            caller.ActiveOrgId is { } organization ? [organization] : [],
            [.. caller.Roles],
            systemRoles is not null && ServerWriters.AdministersPlatform(caller, systemRoles.AdminRoleName));

        // A container of a kind that has no physical path has no address to scope, which a policy that scopes by it denies.
        var address = container.Path is { } physical ? physical.PathValue : string.Empty;
        foreach (var stated in applying)
        {
            var policy = PathAuthorizationPolicies.All().FirstOrDefault(known => string.Equals(known.Name, stated.PolicyName, StringComparison.OrdinalIgnoreCase));
            if (policy is null)
                return Failure.From(ContainerReadLog<TOwner>.PathPolicyUnknown(logger, container.Name, path.Name, stated.PolicyName));

            var decided = policy.Evaluate(address, request);
            if (!decided.HasSucceeded(out var decision))
                return decided.Caused(ContainerReadLog<TOwner>.PathPolicyUndecided(logger, container.Name, path.Name, stated.PolicyName, decided.NoValueReason().Message)).PassUp();

            if (decision is null)
                return Failure.From(ContainerReadLog<TOwner>.PathPolicyUndecided(logger, container.Name, path.Name, stated.PolicyName, "the policy returned no decision"));

            if (!decision.IsAllowed)
                return Failure.From(ContainerReadLog<TOwner>.PathPolicyDenied(logger, caller.UserId, container.Name, path.Name, stated.PolicyName, decision.Reason));
        }

        return Result.Succeeded();
    }
}
