using System.Collections.Generic;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>Supplies the configuration of the workspaces: the rows of <c>workspace.WorkspaceConfiguration</c>.</summary>
/// <remarks>
/// A workspace's display name and purpose are kept in this table, not on the workspace's domain row, so they are declared for the workspace list's search (FDW-8168): a
/// workspace is found by the display name the list shows.
/// </remarks>
public sealed class WorkspaceImplementationConfigurationProvider
    : ImplementationProviderBase<WorkspaceConfiguration, IWorkspaceImplementationConfiguration>,
      IImplementationListSearch
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceImplementationConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by the registration.</param>
    /// <param name="containerName">The table its rows live in -- passed by the registration.</param>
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
        [nameof(WorkspaceConfiguration.DisplayName), nameof(WorkspaceConfiguration.Purpose)];
}
