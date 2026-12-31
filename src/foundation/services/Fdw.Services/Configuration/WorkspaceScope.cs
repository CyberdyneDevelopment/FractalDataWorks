using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>The members one workspace has a link to (FDW-10411). A member made through the scope is owned by the workspace.</summary>
public sealed class WorkspaceScope : ConfigurationScopeBase
{
    private readonly string _workspace;
    private readonly ILogger<WorkspaceScope> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceScope"/> class.</summary>
    /// <param name="workspace">The workspace, by name.</param>
    /// <param name="platformMembers">Whether reads also answer platform-wide members.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceScope(string workspace, PlatformMembers platformMembers, ILogger<WorkspaceScope>? logger)
        : base($"workspace '{workspace}'", platformMembers)
    {
        _workspace = workspace;
        _logger = logger ?? NullLogger<WorkspaceScope>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IFilterNode>> Members<TImplementationConfiguration>(
        IDomainConfigurationProvider<TImplementationConfiguration> domain, CancellationToken cancellationToken = default)
        => domain is IPlacedConfigurationProvider<TImplementationConfiguration> placing
            ? await placing.Placement.InWorkspace(placing.LinkedAs(), _workspace, cancellationToken).ConfigureAwait(false)
            : Failure.From(ConfigurationScopeLog<WorkspaceScope>.DomainNotScoped(_logger, typeof(TImplementationConfiguration).Name, Name));

    /// <inheritdoc />
    /// <remarks>A member that states a workspace as its owner is put there by its provider, and the unit refuses it when that is another workspace.</remarks>
    public override IDisposable? State<TImplementationConfiguration>(
        IDomainConfigurationProvider<TImplementationConfiguration> domain, TImplementationConfiguration record)
        => domain is IPlacedConfigurationProvider<TImplementationConfiguration> placing && placing.TakesStated(record)
            ? StatedPlacement.State(_workspace, placing.StatedKind(record))
            : null;
}
