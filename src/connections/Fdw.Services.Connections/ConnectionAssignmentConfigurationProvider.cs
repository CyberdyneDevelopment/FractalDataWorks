using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections;

/// <summary>Supplies the ConnectionAssignment configuration (FDW-1581).</summary>
public sealed class ConnectionAssignmentConfigurationProvider
    : DomainConfigurationProviderBase<IConnectionAssignmentImplementationConfiguration>,
      IConnectionAssignmentConfigurationProvider,
      IConfigurationTableCarriesTenant
{
    /// <summary>Initializes a new instance of the <see cref="ConnectionAssignmentConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    public ConnectionAssignmentConfigurationProvider(
        ILogger<ConnectionAssignmentConfigurationProvider> logger,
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
    public async Task<Result> Supersede(
        ConnectionAssignmentImplementationConfiguration superseded,
        ConnectionAssignmentImplementationConfiguration replacement,
        CancellationToken cancellationToken = default)
    {
        var scope = await BeginWriteScope(cancellationToken).ConfigureAwait(false);
        if (!scope.HasSucceeded(out var scopeValue)) return scope.PassUp();

        await using var unit = scopeValue!;

        var retired = await Save(superseded, DomainName, DomainName, superseded.Name, unit, cancellationToken).ConfigureAwait(false);
        if (!retired.IsSuccess)
        {
            await unit.Rollback(cancellationToken).ConfigureAwait(false);
            return retired;
        }

        var saved = await Save(replacement, DomainName, DomainName, replacement.Name, unit, cancellationToken).ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            await unit.Rollback(cancellationToken).ConfigureAwait(false);
            return saved;
        }

        return await unit.Commit(cancellationToken).ConfigureAwait(false);
    }

    private const string DomainName = "ConnectionAssignment";
}
