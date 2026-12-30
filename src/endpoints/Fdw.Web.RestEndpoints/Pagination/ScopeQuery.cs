using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Web.RestEndpoints.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.RestEndpoints.Pagination;

/// <summary>
/// The organization, the app and the workspace a list request asks for: <c>?organizationId=</c> keeps the members that belong to one organization, <c>?app=</c> the members that are in
/// one app (FDW-10001), <c>?workspace=</c> the members that one workspace has a link to (FDW-10412).
/// </summary>
/// <remarks>
/// Each is a condition of the list's own query, so the store searches, pages and counts the narrowed list. They only narrow: row security applies to the read as before, so a caller who
/// asks for an organization whose members they cannot see gets none. A blank value asks for nothing, as a blank <c>q</c> does.
/// </remarks>
public sealed class ScopeQuery
{
    /// <summary>The query parameter that holds the organization's id.</summary>
    public const string OrganizationQueryName = "organizationId";

    /// <summary>The query parameter that holds the app's name or slug.</summary>
    public const string AppQueryName = "app";

    /// <summary>The query parameter that holds the workspace's name.</summary>
    public const string WorkspaceQueryName = "workspace";

    /// <summary>Initializes a new instance of the <see cref="ScopeQuery"/> class.</summary>
    /// <param name="organizationId">The organization asked for; null when the request asks for none.</param>
    /// <param name="app">The name or slug of the app asked for; null when the request asks for none.</param>
    /// <param name="workspace">The name of the workspace asked for; null when the request asks for none.</param>
    public ScopeQuery(Guid? organizationId, string? app, string? workspace)
    {
        OrganizationId = organizationId;
        App = app;
        Workspace = workspace;
    }

    /// <summary>Gets the scope of a request that asks for no organization, no app and no workspace.</summary>
    public static ScopeQuery None { get; } = new(null, null, null);

    /// <summary>Gets the organization asked for; null when the request asks for none.</summary>
    public Guid? OrganizationId { get; }

    /// <summary>Gets the name or slug of the app asked for; null when the request asks for none.</summary>
    public string? App { get; }

    /// <summary>Gets the name of the workspace asked for; null when the request asks for none.</summary>
    public string? Workspace { get; }

    /// <summary>Gets whether the request asks for an organization, an app or a workspace, so the list is narrowed.</summary>
    public bool Applies => OrganizationId is not null || App is not null || Workspace is not null;

    /// <summary>Reads what a request asks for.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="context">The current request.</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <returns>The scope; a failure when <c>organizationId</c> is not a GUID.</returns>
    [ReturnsResultCodes(21003)]
    public static Result<ScopeQuery> Parse<TOwner>(HttpContext context, ILogger<TOwner> logger)
    {
        var app = Stated(context, AppQueryName);
        var workspace = Stated(context, WorkspaceQueryName);

        var organization = context.Request.Query[OrganizationQueryName].ToString().Trim();
        if (organization.Length == 0)
            return Result<ScopeQuery>.Succeeded(new ScopeQuery(null, app, workspace));

        return Guid.TryParse(organization, out var organizationId)
            ? Result<ScopeQuery>.Succeeded(new ScopeQuery(organizationId, app, workspace))
            : Failure.From(EndpointLogger<TOwner>.PaginationValueInvalid(logger, OrganizationQueryName, organization, "a GUID"));
    }

    /// <summary>Adds the organization, the app and the workspace to what a list's query already asks, for members linked to apps and to workspaces as one kind.</summary>
    /// <param name="asked">What the query asks; null when it asks nothing.</param>
    /// <param name="kind">What the listed members are, as their app links and their workspace links state it.</param>
    /// <param name="services">The request's services, which hold the host's app links and workspace links.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The filter that asks for all of it, or nothing; or the refusal of the app or the workspace.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IFilterExpression?>> Narrow(
        IFilterExpression? asked, string kind, IServiceProvider services, CancellationToken cancellationToken = default)
        => Narrow(asked, kind, [kind], services, cancellationToken);

    /// <summary>Adds the organization, the app and the workspace to what a list's query already asks.</summary>
    /// <param name="asked">What the query asks; null when it asks nothing.</param>
    /// <param name="kind">What the listed members are, as their app links state it (<see cref="IAppLinkedConfigurationProvider{TImplementationConfiguration}.AppLinkKind"/>).</param>
    /// <param name="workspaceKinds">The kinds the listed members are linked to workspaces as (<see cref="IWorkspaceLinkedConfigurationProvider{TImplementationConfiguration}.LinkKinds()"/>).</param>
    /// <param name="services">The request's services, which hold the host's app links and workspace links.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// The filter that asks for all of it, or nothing when neither the query nor the request asks for anything; a failure when there is no such app, the workspace is not
    /// there or the caller may not view it, or the host has no apps or no workspaces. A request that asks for an app or a workspace is never answered with the whole list.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IFilterExpression?>> Narrow(
        IFilterExpression? asked, string kind, IReadOnlyList<string> workspaceKinds, IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var narrowed = OrganizationId is { } organizationId ? asked.Within(MemberScope.OfOrganization(organizationId)) : asked;
        if (App is { } app)
        {
            var inApp = await ConfigurationAppLinksSource.From(services).InApp(kind, app, cancellationToken).ConfigureAwait(false);
            if (!inApp.HasSucceeded(out var appMembers))
                return inApp.PassUp<IFilterExpression?>();

            narrowed = narrowed.Within(appMembers!);
        }

        if (Workspace is not { } workspace)
            return narrowed is null ? Result<IFilterExpression?>.NoValue() : Result<IFilterExpression?>.Succeeded(narrowed);

        var inWorkspace = await ConfigurationPlacementSource.From(services).InWorkspace(workspaceKinds, workspace, cancellationToken).ConfigureAwait(false);
        return !inWorkspace.HasSucceeded(out var workspaceMembers)
            ? inWorkspace.PassUp<IFilterExpression?>()
            : Result<IFilterExpression?>.Succeeded(narrowed.Within(workspaceMembers!));
    }

    // A blank value asks for nothing.
    private static string? Stated(HttpContext context, string parameter)
    {
        var value = context.Request.Query[parameter].ToString().Trim();
        return value.Length == 0 ? null : value;
    }
}
