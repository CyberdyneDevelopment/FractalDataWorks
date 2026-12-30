using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>
/// Decides who may reach a workspace's documents (FDW-8981), for every route of them: the caller must be able to view the workspace, and then to add documents to it (an
/// upload), change them (a delete) or read them (the list and a file).
/// </summary>
/// <remarks>
/// A caller who cannot view the workspace is answered as though it did not exist (404), so a route cannot be used to find out which workspaces there are. One who can view
/// it and may not read or write is refused with the policy's own coded failure (403). A decision the policy could not make is passed on as it is.
/// </remarks>
internal static class WorkspaceDocumentAccess
{
    /// <summary>Finds a workspace the caller may add a document to, which holds documents.</summary>
    /// <param name="workspaces">The workspaces.</param>
    /// <param name="access">The access policy.</param>
    /// <param name="name">The workspace's name.</param>
    /// <param name="logger">The logger the absence is written to.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The workspace, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IWorkspaceImplementationConfiguration>> ToAdd(
        IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, string name, ILogger logger, CancellationToken cancellationToken = default)
    {
        var found = await ToView(workspaces, access, name, logger, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } workspace)
            return found;

        var permitted = await access.MayAddItems(workspace, DocumentItemType.KindName, cancellationToken).ConfigureAwait(false);
        if (!permitted.IsSuccess)
            return permitted.PassUp<IWorkspaceImplementationConfiguration>();

        var held = WorkspaceItemAllowance.Check(workspace, WorkspaceItemTypes.ByName(DocumentItemType.KindName), logger);
        return !held.IsSuccess ? held.PassUp<IWorkspaceImplementationConfiguration>() : found;
    }

    /// <summary>Finds a workspace the caller may change the documents of.</summary>
    /// <param name="workspaces">The workspaces.</param>
    /// <param name="access">The access policy.</param>
    /// <param name="name">The workspace's name.</param>
    /// <param name="logger">The logger the absence is written to.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The workspace, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IWorkspaceImplementationConfiguration>> ToManage(
        IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, string name, ILogger logger, CancellationToken cancellationToken = default)
    {
        var found = await ToView(workspaces, access, name, logger, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } workspace)
            return found;

        var permitted = await access.MayManageItems(workspace, DocumentItemType.KindName, cancellationToken).ConfigureAwait(false);
        return !permitted.IsSuccess ? permitted.PassUp<IWorkspaceImplementationConfiguration>() : found;
    }

    /// <summary>Finds a workspace the caller may read the documents of.</summary>
    /// <param name="workspaces">The workspaces.</param>
    /// <param name="access">The access policy.</param>
    /// <param name="name">The workspace's name.</param>
    /// <param name="logger">The logger the absence is written to.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The workspace, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IWorkspaceImplementationConfiguration>> ToRead(
        IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, string name, ILogger logger, CancellationToken cancellationToken = default)
    {
        var found = await ToView(workspaces, access, name, logger, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } workspace)
            return found;

        var permitted = await access.MayReadItems(workspace, DocumentItemType.KindName, cancellationToken).ConfigureAwait(false);
        return !permitted.IsSuccess ? permitted.PassUp<IWorkspaceImplementationConfiguration>() : found;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IWorkspaceImplementationConfiguration>> ToView(
        IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, string name, ILogger logger, CancellationToken cancellationToken)
    {
        var found = await workspaces.Get(name, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found.PassUp<IWorkspaceImplementationConfiguration>();

        if (foundValue is not { } workspace)
            return WorkspaceAccessRefusals.Absent<IWorkspaceImplementationConfiguration>(name, logger);

        // Asked first, so someone who may not view the workspace is told that it was not found, whatever they ask to do.
        var viewed = await access.MayViewItems(workspace, DocumentItemType.KindName, cancellationToken).ConfigureAwait(false);
        return !viewed.IsSuccess
            ? viewed.PassUp<IWorkspaceImplementationConfiguration>()
            : Result<IWorkspaceImplementationConfiguration>.Succeeded(workspace);
    }
}
