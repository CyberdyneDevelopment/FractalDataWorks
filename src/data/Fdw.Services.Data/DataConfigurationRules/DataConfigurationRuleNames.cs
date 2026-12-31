using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Options;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Data.Abstractions.DataConfigurationRules;
using Fdw.Services.Data.DataOwners;
using Fdw.Services.Data.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.DataConfigurationRules;

/// <summary>
/// The names of users and owners for data configuration rules (FDW-6346): users through the account lookup the audit uses, organizations through
/// the organization provider, workspaces through the workspaces domain's own provider (the one the workspace pages read). An owner that is not found, or whose
/// name is blank, fails with its own code and is never answered as an empty name. A workspace is named by its <c>Name</c>, the field that identifies it; no other
/// field stands in for it.
/// </summary>
public sealed class DataConfigurationRuleNames : IDataConfigurationRuleNames
{
    private const string OrganizationKind = "Organization";
    private const string WorkspaceKind = "Workspace";

    private readonly ILogger<DataConfigurationRuleNames> _logger;
    private readonly IUserNames _users;
    private readonly IOrganizationConfigurationProvider _organizations;
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IPermissionHolders _holders;
    private readonly ITenantContext _tenant;

    /// <summary>Initializes a new instance of the <see cref="DataConfigurationRuleNames"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="users">The account lookup that names a user.</param>
    /// <param name="organizations">The provider that answers an organization by id.</param>
    /// <param name="workspaces">The provider that answers a workspace by id.</param>
    /// <param name="holders">Who holds <c>datastores:write</c>, the people who may be a custodian.</param>
    /// <param name="tenant">The caller's tenant, whose holders the custodian picker lists.</param>
    public DataConfigurationRuleNames(
        ILogger<DataConfigurationRuleNames>? logger,
        IUserNames users,
        IOrganizationConfigurationProvider organizations,
        IWorkspaceConfigurationProvider workspaces,
        IPermissionHolders holders,
        ITenantContext tenant)
    {
        _logger = logger ?? NullLogger<DataConfigurationRuleNames>.Instance;
        _users = users;
        _organizations = organizations;
        _workspaces = workspaces;
        _holders = holders;
        _tenant = tenant;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> Users(IEnumerable<Guid> userIds, CancellationToken cancellationToken = default)
    {
        var names = new Dictionary<Guid, string>();
        foreach (var id in userIds.Distinct())
        {
            var found = await _users.Get(id, cancellationToken).ConfigureAwait(false);
            if (!found.HasSucceeded(out var foundValue))
                return found.Caused(DataOptionRulesLog<DataConfigurationRuleNames>.UserNotFound(_logger, id.ToString("D"))).WithoutValue().PassUp<IReadOnlyDictionary<Guid, string>>();

            if (string.IsNullOrWhiteSpace(foundValue))
                return Failure.From(DataOptionRulesLog<DataConfigurationRuleNames>.UserNotFound(_logger, id.ToString("D")));

            names[id] = foundValue;
        }

        return Result<IReadOnlyDictionary<Guid, string>>.Succeeded(names);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> Custodians(CancellationToken cancellationToken = default)
    {
        var holders = await DataOptionCustodianHolders.Get(_holders, _tenant, cancellationToken).ConfigureAwait(false);
        if (!holders.HasSucceeded(out var holderValue) || holderValue is null)
            return holders.PassUp<IReadOnlyDictionary<Guid, string>>();

        return await Users(holderValue, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> Owners(string ownerKind, IEnumerable<Guid> ownerIds, CancellationToken cancellationToken = default)
    {
        if (DataOwnerChecks.KindRefusal(_logger, DataOptionOwnerKinds.ForRules(), ownerKind) is { } refused)
            return Failure.From(refused);

        var names = new Dictionary<Guid, string>();
        foreach (var id in ownerIds.Distinct())
        {
            // Only an owner that is not there, or has no name, is OwnerNotFound; a failed read passes up with its own code.
            var name = (await OwnerName(ownerKind, id, cancellationToken).ConfigureAwait(false)).WhenAbsent(
                () => Failure.From(DataOptionRulesLog<DataConfigurationRuleNames>.OwnerNotFound(_logger, ownerKind, id.ToString("D"))));
            if (!name.HasSucceeded(out var nameValue) || nameValue is null)
                return name.PassUp<IReadOnlyDictionary<Guid, string>>();

            names[id] = nameValue;
        }

        return Result<IReadOnlyDictionary<Guid, string>>.Succeeded(names);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<string>> OwnerName(string ownerKind, Guid id, CancellationToken cancellationToken)
        => string.Equals(ownerKind, OrganizationKind, StringComparison.Ordinal) ? OrganizationName(id, cancellationToken)
            : string.Equals(ownerKind, WorkspaceKind, StringComparison.Ordinal) ? WorkspaceName(id, cancellationToken)
            : Task.FromResult(Result<string>.NoValue());

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<string>> WorkspaceName(Guid id, CancellationToken cancellationToken)
    {
        var found = await _workspaces.Get(id, cancellationToken).ConfigureAwait(false);
        return found.HasSucceeded(out var workspace) ? Stated(workspace?.Name) : found.PassUp<string>();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<string>> OrganizationName(Guid id, CancellationToken cancellationToken)
    {
        var found = await _organizations.Get(id, cancellationToken).ConfigureAwait(false);
        return found.HasSucceeded(out var organization) ? Stated(organization?.Name) : found.PassUp<string>();
    }

    [ReturnsResultCodes]
    private static Result<string> Stated(string? name) =>
        string.IsNullOrWhiteSpace(name) ? Result<string>.NoValue() : Result<string>.Succeeded(name);
}
