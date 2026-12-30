using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces.Commands;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Supplies the WorkspaceTemplate configuration.</summary>
/// <remarks>The global and the default tenant share their templates with every tenant, so a name is held once among the two (FDW-10905).</remarks>
public sealed class WorkspaceTemplateConfigurationProvider
    : DomainConfigurationProviderBase<IWorkspaceTemplateImplementationConfiguration, WorkspaceTemplateDomainConfiguration>,
      IWorkspaceTemplateConfigurationProvider,
      IConfigurationNameGate<IWorkspaceTemplateImplementationConfiguration>
{
    /// <summary>The one implementation every template has: what its domain row states and what this provider is registered under.</summary>
    public const string ImplementationName = "WorkspaceTemplate";

    private readonly string _containerName;
    private readonly ILogger<WorkspaceTemplateConfigurationProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceTemplateConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    public WorkspaceTemplateConfigurationProvider(
        ILogger<WorkspaceTemplateConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _containerName = containerName;
        _logger = logger ?? NullLogger<WorkspaceTemplateConfigurationProvider>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> AdmitsName(
        IWorkspaceTemplateImplementationConfiguration record, string name, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => SharedConfigurationName.Admits<WorkspaceTemplateDomainConfiguration, WorkspaceTemplateConfigurationProvider>(
            unit, new DataStoreTarget(DataStoreName, PathName, _containerName), record.Id, name, record.TenantId, _logger, cancellationToken);
}
