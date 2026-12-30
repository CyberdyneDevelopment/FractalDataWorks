using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Users.Abstractions;
using Fdw.Services.Users.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Users;

/// <summary>
/// The default <see cref="IUserTenantsHeld"/>: the memberships that name a person are read from the user tenant implementation table by the person's
/// id, and each is kept only if its domain row is still the current one and not deleted (FDW-2676).
/// </summary>
/// <remarks>
/// The person's id is a uniqueidentifier column, so it is asked for as the Guid it is. A person who holds more memberships than the configured
/// most (FDW-7103: the users option's declared <c>MaxMemberships</c>) fails the read, as the lookup of their domain rows carries a key for each.
/// </remarks>
public sealed class UserTenantsHeld : IUserTenantsHeld
{
    private static readonly string[] ByRowId = ["RowId"];

    private readonly ConfigurationRowReader _memberships;
    private readonly ConfigurationRowReader _domains;
    private readonly ILogger<UserTenantsHeld> _logger;
    private readonly int _maxMemberships;

    /// <summary>Initializes a new instance of the <see cref="UserTenantsHeld"/> class.</summary>
    /// <param name="gateways">Reaches the configuration store.</param>
    /// <param name="dataStoreName">The data store the tables are in.</param>
    /// <param name="pathName">The path of the user tenant tables.</param>
    /// <param name="maxMemberships">The most memberships one person may hold for a read to answer, as the users option's registration resolved it.</param>
    /// <param name="logger">The logger.</param>
    public UserTenantsHeld(IConfigurationGatewayProvider gateways, string dataStoreName, string pathName, int maxMemberships, ILogger<UserTenantsHeld>? logger)
    {
        _maxMemberships = maxMemberships;
        _logger = logger ?? NullLogger<UserTenantsHeld>.Instance;
        _memberships = new ConfigurationRowReader(gateways, dataStoreName, pathName, "UserTenantsConfiguration", _logger.ForOwner<ConfigurationRowReader>());
        _domains = new ConfigurationRowReader(gateways, dataStoreName, pathName, "UserTenants", _logger.ForOwner<ConfigurationRowReader>());
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<HeldTenant>>> Get(Guid userId, CancellationToken cancellationToken = default)
    {
        var asked = await _memberships.Page(Condition("UserId", "Equal", userId), ByRowId, 0, _maxMemberships + 1, true, cancellationToken).ConfigureAwait(false);
        if (!asked.HasSucceeded(out var askedValue))
        {
            return asked.PassUp<IReadOnlyList<HeldTenant>>();
        }

        if (askedValue!.Count > _maxMemberships)
        {
            return Failure.From(UserTenantsHeldLog<UserTenantsHeld>.TooManyMemberships(_logger, userId.ToString("D"), _maxMemberships));
        }

        if (askedValue.Count == 0)
        {
            UserTenantsHeldLog<UserTenantsHeld>.Read(_logger, userId.ToString("D"), 0);
            return Result<IReadOnlyList<HeldTenant>>.Succeeded([]);
        }

        try
        {
            // A membership names its domain row by the row's durable Id, which every version of it keeps (FDW-4239): it stays attached through a re-save of the row.
            var keys = askedValue.Select(row => row.Identifier("UserTenantsId") ?? throw new InvalidOperationException("a membership has no domain row")).Distinct().ToList();
            var current = await _domains.Page(Condition("Id", "In", keys.Cast<object>().ToList()), ByRowId, 0, keys.Count, true, cancellationToken).ConfigureAwait(false);
            if (!current.HasSucceeded(out var currentValue))
            {
                return current.PassUp<IReadOnlyList<HeldTenant>>();
            }

            var present = currentValue!.Select(row => row.Identifier("Id")).ToHashSet();
            var held = askedValue
                .Where(row => present.Contains(row.Identifier("UserTenantsId")))
                .Select(row => new HeldTenant(
                    row.Identifier("TenantId") ?? throw new InvalidOperationException("a membership has no tenant"),
                    row.Flag("IsDefault") ?? throw new InvalidOperationException("a membership does not say whether it is the default"),
                    row.Identifier("DefaultOrganizationId")))
                .ToList();
            UserTenantsHeldLog<UserTenantsHeld>.Read(_logger, userId.ToString("D"), held.Count);
            return Result<IReadOnlyList<HeldTenant>>.Succeeded(held);
        }
        catch (InvalidOperationException unreadable)
        {
            return Failure.From(UserTenantsHeldLog<UserTenantsHeld>.MembershipUnreadable(_logger, userId.ToString("D"), unreadable.Message));
        }
    }

    private static FilterCondition Condition(string column, string operatorName, object value)
        => new() { PropertyName = column, Operator = FilterOperators.ByName(operatorName), Value = value };
}
