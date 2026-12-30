using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Users.Commands;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Logging;
using Fdw.Services.Users.Models;
using Fdw.Services.Users.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users;

/// <summary>Supplies the Users configuration.</summary>
[NotLimitedToTenant("A person can belong to several tenants.")]
public sealed class UserConfigurationProvider
    : DomainConfigurationProviderBase<IUserImplementationConfiguration, UserDomainConfiguration>,
      IUserConfigurationProvider,
      IConfigurationFieldSearch
{
    /// <summary>Initializes a new instance of the <see cref="UserConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    public UserConfigurationProvider(
        ILogger<UserConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }

    /// <inheritdoc />
    /// <remarks>A user has no description, so a list search looks at these fields alone (RUI-1642).</remarks>
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(UserDomainConfiguration.Name), nameof(UserDomainConfiguration.Email)];

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IUserImplementationConfiguration>> Change(
        Guid id, Func<IUserImplementationConfiguration, Result> change, CancellationToken cancellationToken = default)
        => ChangeStored(id, change, cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IUserImplementationConfiguration>> GetUncached(Guid id, CancellationToken cancellationToken = default)
        => GetStored(id, cancellationToken);
}
