using System.Collections.Generic;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>Supplies the configuration of the workspaces of one type: the rows of that type's own table (FDW-9443).</summary>
/// <typeparam name="TConfiguration">The configuration record of the workspace type this provider reads and saves.</typeparam>
/// <remarks>
/// A workspace's display name and purpose are kept in the type's table, not on the workspace's domain row, so each declares them for the workspace list's search (FDW-8168):
/// a workspace is found by the display name the list shows. One provider is registered for each type, under the type's name, on the domain provider.
/// </remarks>
public sealed class WorkspaceImplementationConfigurationProvider<TConfiguration>
    : ImplementationProviderBase<TConfiguration, IWorkspaceImplementationConfiguration>,
      IImplementationListSearch
    where TConfiguration : WorkspaceConfigurationBase, IWorkspaceImplementationConfiguration, new()
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceImplementationConfigurationProvider{TConfiguration}"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by the type's registration.</param>
    /// <param name="containerName">The table its rows live in -- the one the type declares.</param>
    public WorkspaceImplementationConfigurationProvider(
        ILogger<WorkspaceImplementationConfigurationProvider<TConfiguration>> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } =
        [nameof(WorkspaceConfigurationBase.DisplayName), nameof(WorkspaceConfigurationBase.Purpose)];
}
