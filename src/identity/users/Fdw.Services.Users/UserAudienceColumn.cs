using System;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users;

/// <summary>
/// Checks at start that a store declaring the users table declares its audience column (FDW-8366). Without the column every user would be
/// read as having no audience, which cannot be told from a user who has none.
/// </summary>
internal static class UserAudienceColumn
{
    /// <summary>Checks what a store declares of the users table. A store that does not declare the table passes.</summary>
    /// <param name="gateways">Answers the store.</param>
    /// <param name="dataStore">The store the users are in.</param>
    /// <param name="pathName">The path the users table is in.</param>
    /// <param name="containerName">The users table.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success, or the coded reason the host does not start.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static Result Check(
        IConfigurationGatewayProvider gateways, string dataStore, string pathName, string containerName, ILogger<DefaultUserServiceType> logger)
    {
        var gateway = gateways.Get(dataStore);
        if (!gateway.HasSucceeded(out var gatewayValue))
            return gateway.PassUp();

        // A success that holds no gateway checks nothing, so it is a refusal, never a pass, as in InheritedSettingsContainers.
        if (gatewayValue is not { } tree)
            return Failure.From(UserLog<DefaultUserServiceType>.UsersStoreUnanswered(logger, dataStore));

        var undeclared = tree.DataStores
            .Where(store => string.Equals(store.Name, dataStore, StringComparison.Ordinal))
            .SelectMany(store => store.Paths)
            .Where(path => string.Equals(path.Name, pathName, StringComparison.Ordinal))
            .SelectMany(path => path.Containers)
            .Where(container => string.Equals(container.Name, containerName, StringComparison.Ordinal))
            .Any(container => !container.Schema.Fields.Any(
                field => string.Equals(field.Name, nameof(IUserImplementationConfiguration.AudienceTenantId), StringComparison.OrdinalIgnoreCase)));
        return undeclared
            ? Failure.From(UserLog<DefaultUserServiceType>.AudienceColumnNotDeclared(
                logger, dataStore, $"{pathName}.{containerName}", nameof(IUserImplementationConfiguration.AudienceTenantId)))
            : Result.Succeeded();
    }
}
