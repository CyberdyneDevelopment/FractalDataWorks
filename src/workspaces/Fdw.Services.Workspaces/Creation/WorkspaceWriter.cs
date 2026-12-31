using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Creation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Makes a workspace through the workspace domain's provider, then its permissions.</summary>
public sealed class WorkspaceWriter : IWorkspaceWriter
{
    private const string DomainName = "Workspace";

    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly IEnumerable<ICreatedWith<NewWorkspace>> _createdWith;
    private readonly ILogger<WorkspaceWriter> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspaceWriter"/> class.</summary>
    /// <param name="workspaces">Reads and writes workspaces.</param>
    /// <param name="createdWith">What the host's packages make with a workspace.</param>
    /// <param name="logger">The logger.</param>
    public WorkspaceWriter(
        IWorkspaceConfigurationProvider workspaces, IEnumerable<ICreatedWith<NewWorkspace>> createdWith, ILogger<WorkspaceWriter>? logger = null)
    {
        _workspaces = workspaces;
        _createdWith = createdWith;
        _logger = logger ?? NullLogger<WorkspaceWriter>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Guid>> Create(NewWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var configuration = workspace.Configuration;
        return await CreationRun.Run(
            workspace, configuration.Id, Called(configuration), _createdWith,
            token => Write(configuration, token),
            token => RemoveRow(configuration.Id, token),
            _logger, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Remove(NewWorkspace workspace, CancellationToken cancellationToken = default)
        => CreationRun.Remove(
            workspace, workspace.Configuration.Id, Called(workspace.Configuration), _createdWith, token => RemoveRow(workspace.Configuration.Id, token), _logger).WaitAsync(cancellationToken);

    private static string Called(IWorkspaceImplementationConfiguration configuration) => string.Concat("workspace '", configuration.Name, "'");

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Write(IWorkspaceImplementationConfiguration configuration, CancellationToken cancellationToken)
        => await _workspaces.Create(configuration, DomainName, configuration.Implementation, configuration.Name, cancellationToken).ConfigureAwait(false);

    // A row that is not there is what is asked for.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RemoveRow(Guid workspaceId, CancellationToken cancellationToken)
    {
        var found = await _workspaces.Get(workspaceId, cancellationToken).ConfigureAwait(false);
        if (found.IsNone) return Result.Succeeded();

        return found.IsSuccess
            ? await _workspaces.Delete(workspaceId, cancellationToken).ConfigureAwait(false)
            : found.PassUp();
    }
}
