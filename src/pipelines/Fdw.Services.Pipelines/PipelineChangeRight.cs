using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Pipelines.Logging;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines;

/// <summary>Judges the right to make and change pipelines (FDW-11040).</summary>
public sealed class PipelineChangeRight : IPipelineChangeRight
{
    private const string Kind = "Pipeline";
    private const string WritesAnyWorkspace = "workspaces:write";

    private readonly IServiceScopeFactory _scopes;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly ILogger<PipelineChangeRight> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineChangeRight"/> class.</summary>
    /// <param name="scopes">Opens the scope the workspace services are read in.</param>
    /// <param name="authentication">The caller.</param>
    /// <param name="logger">The logger.</param>
    public PipelineChangeRight(IServiceScopeFactory scopes, IAuthenticationContextAccessor authentication, ILogger<PipelineChangeRight>? logger = null)
    {
        _scopes = scopes;
        _authentication = authentication;
        _logger = logger ?? NullLogger<PipelineChangeRight>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> MayCreate(IConfigurationPlacement placement, PlacementRequest request, CancellationToken cancellationToken = default)
    {
        var judged = await placement.JudgeDefaultPlace(request, cancellationToken).ConfigureAwait(false);
        if (!judged.HasSucceeded(out var may)) return judged.PassUp();

        return may
            ? Result.Succeeded()
            : Failure.From(PipelineAccessLog<PipelineChangeRight>.CreateNotPermitted(_logger, request.Name));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> MayChange(Guid pipelineId, string name, IReadOnlyCollection<string?> implementations, CancellationToken cancellationToken = default)
    {
        if (_authentication.Current is not { ActiveTenantId: { } tenantId } caller)
            return Failure.From(PipelineAccessLog<PipelineChangeRight>.NoTenant(_logger, name));

        using var scope = _scopes.CreateScope();
        if (scope.ServiceProvider.GetService<IWorkspaceResourceOwners>() is not { } owners
            || scope.ServiceProvider.GetService<IWorkspaceConfigurationProvider>() is not { } workspaces
            || scope.ServiceProvider.GetService<IWorkspaceAccessPolicy>() is not { } access)
            return Failure.From(PipelineAccessLog<PipelineChangeRight>.RightUnavailable(_logger, name));

        var owning = await LiveOwners(owners, workspaces, Kind, pipelineId, tenantId, cancellationToken).ConfigureAwait(false);
        if (!owning.HasSucceeded(out var live) || live is null) return owning.PassUp();

        PipelineAccessLog<PipelineChangeRight>.Judging(_logger, name, live.Count);
        if (live.Count == 0)
        {
            // Only an interactive pipeline with no owner is changed, and only by a holder of workspaces:write.
            return implementations.All(IsInteractive) && PermissionCoverage.Covers(caller.Permissions, WritesAnyWorkspace)
                ? Result.Succeeded()
                : Failure.From(PipelineAccessLog<PipelineChangeRight>.HasNoOwner(_logger, name));
        }

        foreach (var workspace in live)
        {
            var permitted = await access.MayManageItems(workspace, Kind, cancellationToken).ConfigureAwait(false);
            if (permitted.IsSuccess) continue;
            if (!permitted.IsFailure || !WorkspaceAccessRefusals.IsRefusal(permitted)) return permitted;

            permitted.LogAndEnd(reason => PipelineAccessLog<PipelineChangeRight>.OwnerRefuses(_logger, name, workspace.Id, reason.Message));
            return Failure.From(PipelineAccessLog<PipelineChangeRight>.ChangeNotPermitted(_logger, name, workspace.Id));
        }

        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> ManagesOwnerOf(string resourceKind, Guid resourceId, CancellationToken cancellationToken = default)
    {
        if (_authentication.Current is not { ActiveTenantId: { } tenantId } caller) return Result<bool>.Succeeded(false);
        if (PermissionCoverage.Covers(caller.Permissions, WritesAnyWorkspace)) return Result<bool>.Succeeded(true);

        using var scope = _scopes.CreateScope();
        if (scope.ServiceProvider.GetService<IWorkspaceResourceOwners>() is not { } owners
            || scope.ServiceProvider.GetService<IWorkspaceConfigurationProvider>() is not { } workspaces
            || scope.ServiceProvider.GetService<IWorkspaceAccessPolicy>() is not { } access)
            return Failure.From(PipelineAccessLog<PipelineChangeRight>.RightUnavailable(_logger, resourceKind));

        var owning = await LiveOwners(owners, workspaces, resourceKind, resourceId, tenantId, cancellationToken).ConfigureAwait(false);
        if (!owning.HasSucceeded(out var live) || live is null) return owning.PassUp<bool>();

        foreach (var workspace in live)
        {
            var permitted = await access.MayManageItems(workspace, Kind, cancellationToken).ConfigureAwait(false);
            if (permitted.IsSuccess) return Result<bool>.Succeeded(true);
            if (!permitted.IsFailure || !WorkspaceAccessRefusals.IsRefusal(permitted)) return permitted.PassUp<bool>();

            permitted.LogAndEnd(reason => PipelineAccessLog<PipelineChangeRight>.OwnerRefuses(_logger, resourceKind, workspace.Id, reason.Message));
        }

        return Result<bool>.Succeeded(false);
    }

    private static bool IsInteractive(string? implementation)
        => implementation is not null && PipelineTypes.ByName(implementation).RequiresPerson;

    // The workspaces that own the resource and are still there. They are read as the system: who owns it must not depend on what the caller sees.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>> LiveOwners(
        IWorkspaceResourceOwners owners, IWorkspaceConfigurationProvider workspaces, string resourceKind, Guid resourceId, Guid tenantId, CancellationToken cancellationToken)
    {
        var rows = await owners.Owners(resourceKind, resourceId, tenantId, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null) return rows.PassUp<IReadOnlyList<IWorkspaceImplementationConfiguration>>();

        List<Guid> ids = [.. rowsValue.Select(row => row.WorkspaceId).Distinct()];
        if (ids.Count == 0) return Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Succeeded([]);

        using (new SystemAuthenticationContextScope(_authentication, tenantId))
        {
            var read = await workspaces.Get(ids, ConfigurationLevels.Children, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (read.IsNone) return Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Succeeded([]);
            return read.HasSucceeded(out var readValue) && readValue is not null
                ? Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Succeeded([.. readValue])
                : read.PassUp<IReadOnlyList<IWorkspaceImplementationConfiguration>>();
        }
    }
}
