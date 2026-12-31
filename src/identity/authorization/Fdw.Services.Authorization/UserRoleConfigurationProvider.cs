using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization.Commands;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.Logging;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authorization;

/// <summary>Supplies the UserRole configuration.</summary>
[NotLimitedToTenant("A person can belong to several tenants.")]
public sealed class UserRoleConfigurationProvider
    : DomainConfigurationProviderBase<IUserRoleImplementationConfiguration>,
      IUserRoleConfigurationProvider
{
    /// <summary>Initializes a new instance of the <see cref="UserRoleConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    public UserRoleConfigurationProvider(
        ILogger<UserRoleConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<int>> RemoveAssignmentsOf(Guid roleId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var held = await Find<IUserRoleImplementationConfiguration>(assignment => assignment.RoleId == roleId, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue) || heldValue is null) return held.PassUp<int>();

        var assignments = heldValue;
        for (var i = 0; i < assignments.Count; i++)
        {
            var removed = await Delete(assignments[i].Id, unit, cancellationToken).ConfigureAwait(false);
            if (!removed.IsSuccess) return removed.PassUp<int>();
        }

        return Result<int>.Succeeded(assignments.Count);
    }
}
