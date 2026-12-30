using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Logging;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authorization;

/// <summary>
/// The default <see cref="IUserRolesHeld"/>: the assignments that name a person are read from the user role implementation table by the person's id,
/// and each is kept only if its domain row is still the current one and not deleted (FDW-2668).
/// </summary>
/// <remarks>
/// The id is asked for in both spellings of a Guid, since the text may have been written in either, and each row is then compared as the Guid it is
/// (FDW-532). A person who holds more assignments than the configured most (FDW-7103: the option's declared <c>MaxRoleAssignments</c>) fails the read, as the lookup of their domain rows carries a key
/// for each.
/// </remarks>
public sealed class UserRolesHeld : IUserRolesHeld
{
    private static readonly string[] ByRowId = ["RowId"];

    private readonly ConfigurationRowReader _assignments;
    private readonly ConfigurationRowReader _domains;
    private readonly ConfigurationRowReader _roles;
    private readonly ILogger<UserRolesHeld> _logger;
    private readonly int _maxAssignments;

    /// <summary>Initializes a new instance of the <see cref="UserRolesHeld"/> class.</summary>
    /// <param name="gateways">Reaches the configuration store.</param>
    /// <param name="dataStoreName">The data store the tables are in.</param>
    /// <param name="pathName">The path of the authorization tables.</param>
    /// <param name="maxAssignments">The most assignments one person may hold for a read to answer, as the authorization option's registration resolved it.</param>
    /// <param name="logger">The logger.</param>
    public UserRolesHeld(IConfigurationGatewayProvider gateways, string dataStoreName, string pathName, int maxAssignments, ILogger<UserRolesHeld>? logger)
    {
        _maxAssignments = maxAssignments;
        _logger = logger ?? NullLogger<UserRolesHeld>.Instance;
        _assignments = new ConfigurationRowReader(gateways, dataStoreName, pathName, "UserRoleConfiguration", _logger.ForOwner<ConfigurationRowReader>());
        _domains = new ConfigurationRowReader(gateways, dataStoreName, pathName, "UserRole", _logger.ForOwner<ConfigurationRowReader>());
        _roles = new ConfigurationRowReader(gateways, dataStoreName, pathName, "Role", _logger.ForOwner<ConfigurationRowReader>());
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<HeldRole>>> Get(Guid userId, CancellationToken cancellationToken = default)
    {
        var asked = await _assignments.Page(
            In("UserId", [userId.ToString("D").ToLowerInvariant(), userId.ToString("D").ToUpperInvariant()]), ByRowId, 0, _maxAssignments + 1, true, cancellationToken)
            .ConfigureAwait(false);
        if (!asked.HasSucceeded(out var askedValue))
        {
            return asked.PassUp<IReadOnlyList<HeldRole>>();
        }

        if (askedValue!.Count > _maxAssignments)
        {
            return Failure.From(UserRolesHeldLog<UserRolesHeld>.TooManyAssignments(_logger, userId.ToString("D"), _maxAssignments));
        }

        try
        {
            var named = askedValue.Where(row => Guid.TryParse(row.Text("UserId"), out var holder) && holder == userId).ToList();
            if (named.Count == 0)
            {
                UserRolesHeldLog<UserRolesHeld>.Read(_logger, userId.ToString("D"), 0);
                return Result<IReadOnlyList<HeldRole>>.Succeeded([]);
            }

            // An assignment names its domain row by the row's durable Id, which every version of it keeps (FDW-4240): it stays attached through a re-save of the row.
            var keys = named.Select(row => row.Identifier("UserRoleId") ?? throw new InvalidOperationException("an assignment has no domain row")).Distinct().ToList();
            var current = await _domains.Page(In("Id", keys.Cast<object>().ToList()), ByRowId, 0, keys.Count, true, cancellationToken).ConfigureAwait(false);
            if (!current.HasSucceeded(out var currentValue))
            {
                return current.PassUp<IReadOnlyList<HeldRole>>();
            }

            var present = currentValue!.Select(row => row.Identifier("Id")).ToHashSet();
            var held = named
                .Where(row => present.Contains(row.Identifier("UserRoleId")))
                .Select(row => new HeldRole(
                    row.Identifier("RoleId") ?? throw new InvalidOperationException("an assignment has no role"),
                    row.Identifier("TenantId") ?? throw new InvalidOperationException("an assignment has no tenant"),
                    row.Moment("ExpiresAt")))
                .ToList();

            // Every role an assignment names must still exist (FDW-5222). One that does not is refused by name rather than handed on:
            // a caller that looked it up would find nothing, and the person's profile would fail to read with nothing saying why.
            var missing = await MissingRole(held, cancellationToken).ConfigureAwait(false);
            if (!missing.HasSucceeded(out var missingValue))
            {
                return missing.PassUp<IReadOnlyList<HeldRole>>();
            }

            if (missingValue is { } roleId)
            {
                return Failure.From(UserRolesHeldLog<UserRolesHeld>.AssignedRoleMissing(_logger, userId.ToString("D"), roleId.ToString("D")));
            }

            UserRolesHeldLog<UserRolesHeld>.Read(_logger, userId.ToString("D"), held.Count);
            return Result<IReadOnlyList<HeldRole>>.Succeeded(held);
        }
        catch (InvalidOperationException unreadable)
        {
            return Failure.From(UserRolesHeldLog<UserRolesHeld>.AssignmentUnreadable(_logger, userId.ToString("D"), unreadable.Message));
        }
    }

    // The first role an assignment names that has no current, undeleted row, or none when every one is there.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid?>> MissingRole(IReadOnlyList<HeldRole> held, CancellationToken cancellationToken)
    {
        var named = held.Select(role => role.RoleId).Distinct().ToList();
        if (named.Count == 0)
        {
            return Result<Guid?>.NoValue();
        }

        var roles = await _roles.Page(In("Id", named.Cast<object>().ToList()), ByRowId, 0, named.Count, true, cancellationToken).ConfigureAwait(false);
        if (!roles.HasSucceeded(out var rolesValue))
        {
            return roles.PassUp<Guid?>();
        }

        var present = rolesValue!.Select(row => row.Identifier("Id")).ToHashSet();
        foreach (var roleId in named)
        {
            if (!present.Contains(roleId))
            {
                return Result<Guid?>.Succeeded(roleId);
            }
        }

        return Result<Guid?>.NoValue();
    }

    private static FilterCondition In(string column, IReadOnlyList<object> values)
        => new() { PropertyName = column, Operator = FilterOperators.ByName("In"), Value = values.ToList() };
}
