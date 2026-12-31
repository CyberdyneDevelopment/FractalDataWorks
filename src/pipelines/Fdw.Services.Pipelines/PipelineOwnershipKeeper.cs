using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Logging;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines;

/// <summary>Keeps a pipeline that is not interactive in a workspace (FDW-11040).</summary>
public sealed class PipelineOwnershipKeeper : IWorkspaceOwnershipKeeper
{
    private const string Kind = "Pipeline";
    private const string WritesAnyWorkspace = "workspaces:write";

    private readonly IDomainRecordProvider<DomainConfiguration> _pipelines;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly ILogger<PipelineOwnershipKeeper> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineOwnershipKeeper"/> class.</summary>
    /// <param name="pipelines">Reads the pipelines' records.</param>
    /// <param name="authentication">The caller.</param>
    /// <param name="logger">The logger.</param>
    public PipelineOwnershipKeeper(
        IDomainRecordProvider<DomainConfiguration> pipelines, IAuthenticationContextAccessor authentication, ILogger<PipelineOwnershipKeeper>? logger = null)
    {
        _pipelines = pipelines;
        _authentication = authentication;
        _logger = logger ?? NullLogger<PipelineOwnershipKeeper>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> AdmitsDetach(
        IWorkspaceImplementationConfiguration workspace, WorkspaceResourceConfiguration resource, CancellationToken cancellationToken = default)
    {
        var kept = await Kept(workspace, [resource], cancellationToken).ConfigureAwait(false);
        if (!kept.HasSucceeded(out var names) || names is null) return kept.PassUp();

        return names.Count == 0
            ? Result.Succeeded()
            : Failure.From(PipelineAccessLog<PipelineOwnershipKeeper>.MustKeepOwner(_logger, names[0], workspace.Name));
    }

    /// <inheritdoc />
    /// <remarks>A pipeline nobody owns is given an owner only by a holder of <c>workspaces:write</c>.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> AdmitsAdoption(string kind, Guid resourceId, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(kind, Kind, StringComparison.Ordinal)
            || (_authentication.Current is { } caller && PermissionCoverage.Covers(caller.Permissions, WritesAnyWorkspace)))
            return Result.Succeeded();

        var read = await _pipelines.Get([resourceId], cancellationToken).ConfigureAwait(false);
        if (read.IsNone) return Result.Succeeded();
        if (!read.HasSucceeded(out var records) || records is null) return read.PassUp();

        // A pipeline the caller does not see is left to the attach, which answers that it is not there.
        return records.Count == 0
            ? Result.Succeeded()
            : Failure.From(PipelineAccessLog<PipelineOwnershipKeeper>.HasNoOwner(_logger, records[0].Name));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> AdmitsDelete(IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default)
    {
        var kept = await Kept(workspace, workspace.Resources, cancellationToken).ConfigureAwait(false);
        if (!kept.HasSucceeded(out var names) || names is null) return kept.PassUp();

        return names.Count == 0
            ? Result.Succeeded()
            : Failure.From(PipelineAccessLog<PipelineOwnershipKeeper>.WorkspaceOwnsPipelines(_logger, workspace.Name, string.Join(", ", names)));
    }

    // The names of the owned pipelines among these resources that must have an owner. A row whose pipeline is gone keeps nothing.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<string>>> Kept(
        IWorkspaceImplementationConfiguration workspace, IEnumerable<WorkspaceResourceConfiguration> resources, CancellationToken cancellationToken)
    {
        var owns = WorkspaceResourceRelationships.ByName("Owns").Name;
        List<Guid> ids = [.. resources
            .Where(resource => string.Equals(resource.ResourceType, Kind, StringComparison.Ordinal)
                && string.Equals(resource.Relationship, owns, StringComparison.Ordinal))
            .Select(resource => resource.ResourceId)];
        if (ids.Count == 0) return Result<IReadOnlyList<string>>.Succeeded([]);

        if (workspace.TenantId is not { } tenantId)
            return Failure.From(PipelineAccessLog<PipelineOwnershipKeeper>.NoTenant(_logger, workspace.Name));

        using (new SystemAuthenticationContextScope(_authentication, tenantId))
        {
            var read = await _pipelines.Get(ids, cancellationToken).ConfigureAwait(false);
            if (read.IsNone) return Result<IReadOnlyList<string>>.Succeeded([]);
            return read.HasSucceeded(out var records) && records is not null
                ? Result<IReadOnlyList<string>>.Succeeded([.. records
                    .Where(record => record.Implementation is null || !PipelineTypes.ByName(record.Implementation).RequiresPerson)
                    .Select(record => record.Name)])
                : read.PassUp<IReadOnlyList<string>>();
        }
    }
}
