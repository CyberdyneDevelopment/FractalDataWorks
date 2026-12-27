using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions.Paths;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Decides whether a caller may read a container that states who may: the permission the container asks for and the policies of its path. A data gateway asks it
/// for every read, whatever the read is for (rows, the values of a field, a preview, the source of a graph), before the read reaches a connection.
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
    /// <summary>Says why the caller may not run <paramref name="command"/> on <paramref name="container"/>, or nothing when it may.</summary>
    /// <param name="command">The command about to run.</param>
    /// <param name="container">The container it runs on, in the tree of its store.</param>
    /// <param name="caller">The caller of the current flow, or <see langword="null"/> when none is established.</param>
    /// <param name="systemRoles">The host's system roles, which say who administers the platform; without them nobody does.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The refusal, or <see langword="null"/> when the command is no read or the read is admitted.</returns>
    public static IGenericMessage? Refusal(
        IGenericCommand command, IDataContainer container, IAuthenticationContext? caller, ISystemRoleConfiguration? systemRoles, ILogger logger)
    {
        if (command is not (IQueryCommand or IFindCommand or IVectorizedDataCommand) || caller is { IsSystemContext: true })
            return null;

        return Read(command, container)
            .Select(read => RefusalOf(read, caller, systemRoles, logger))
            .FirstOrDefault(refusal => refusal is not null);
    }

    // The container itself and every other one the command names, in whichever path and store of the connection it is found: a name two paths hold is refused by
    // the translator, so judging both of them refuses nothing that would have run.
    private static IEnumerable<IDataContainer> Read(IGenericCommand command, IDataContainer container)
    {
        var others = ContainersJoined.By(command, container.Name);
        if (others.Count == 0)
            return [container];

        var store = container.Parent.Store;
        var stores = store is ISiblingDataStores { Siblings: { } siblings } ? siblings.Prepend(store) : [store];
        return stores
            .SelectMany(held => held.Paths)
            .SelectMany(path => path.Containers)
            .Where(other => others.Contains(other.Name, StringComparer.OrdinalIgnoreCase))
            .Prepend(container);
    }

    private static IGenericMessage? RefusalOf(IDataContainer container, IAuthenticationContext? caller, ISystemRoleConfiguration? systemRoles, ILogger logger)
    {
        if (container.Parent is not IGuardedDataPath path)
            return null;

        var permission = path.RequiredPermission(container.Name);
        var asksPermission = !string.IsNullOrWhiteSpace(permission);
        if (!asksPermission && path.Policies.Count == 0)
            return null;

        if (caller is null)
            return ContainerReadLog.ContainerCallerNotIdentified(logger, container.Name);

        if (asksPermission && !PermissionCoverage.Covers(caller.Permissions, permission!))
            return DataGatewayLogger.ContainerAccessDenied(logger, container.Name, permission!);

        return PolicyRefusal(container, path, caller, systemRoles, logger);
    }

    private static IGenericMessage? PolicyRefusal(
        IDataContainer container, IGuardedDataPath path, IAuthenticationContext caller, ISystemRoleConfiguration? systemRoles, ILogger logger)
    {
        // A row stored without a tenant is stamped with one of the platform's own, so a policy of those is for every caller, like one that states none.
        var applying = path.Policies
            .Where(policy => policy.TenantId is not { } tenant || PlatformTenants.Owns(tenant) || tenant == caller.ActiveTenantId)
            .ToList();
        if (applying.Count == 0)
            return null;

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
                return ContainerReadLog.PathPolicyUnknown(logger, container.Name, path.Name, stated.PolicyName);

            var decided = policy.Evaluate(address, request);
            if (decided is not { IsSuccess: true, Value: { } decision })
                return ContainerReadLog.PathPolicyUndecided(logger, container.Name, path.Name, stated.PolicyName);

            if (!decision.IsAllowed)
                return ContainerReadLog.PathPolicyDenied(logger, caller.UserId, container.Name, path.Name, stated.PolicyName, decision.Reason);
        }

        return null;
    }
}
