using System.Collections.Generic;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>Supplies the Workspace implementation's own configuration.</summary>
/// <remarks>
/// A workspace's display name and purpose are kept in this table, not on the workspace's domain row, so it declares them for the workspace list's search (FDW-8168):
/// a workspace is found by the display name the list shows.
/// </remarks>
public sealed class WorkspaceImplementationConfigurationProvider
    : ImplementationProviderBase<WorkspaceImplementationConfiguration, IWorkspaceImplementationConfiguration>,
      IWorkspaceImplementationConfigurationProvider,
      IImplementationListSearch
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceImplementationConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    public WorkspaceImplementationConfigurationProvider(
        ILogger<WorkspaceImplementationConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } =
        [nameof(WorkspaceImplementationConfiguration.DisplayName), nameof(WorkspaceImplementationConfiguration.Purpose)];
}
