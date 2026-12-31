using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Etl.Projects.Abstractions.Configuration;
using Fdw.Web.Clients.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Projects.Clients;

/// <summary>
/// HTTP API client for ETL project orchestration endpoints.
/// Un-sealed with virtual methods for Moq testability per FDW test conventions.
/// </summary>
public class ProjectApiClient : ApiClientBase, IProjectApiClient
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectApiClient"/> class.
    /// </summary>
    public ProjectApiClient(HttpClient httpClient, ILogger<ProjectApiClient> logger)
        : base(httpClient, logger)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<IReadOnlyList<ProjectConfiguration>>> ListProjects(
        CancellationToken cancellationToken = default)
        => Get<IReadOnlyList<ProjectConfiguration>>("projects", cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<ProjectConfiguration>> GetProject(
        Guid projectId,
        CancellationToken cancellationToken = default)
        => Get<ProjectConfiguration>($"projects/{projectId}", cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<ProjectConfiguration>> CreateProject(
        ProjectConfiguration request,
        CancellationToken cancellationToken = default)
        => Post<ProjectConfiguration, ProjectConfiguration>("projects", request, cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<ProjectConfiguration>> UpdateProject(
        Guid projectId,
        ProjectConfiguration request,
        CancellationToken cancellationToken = default)
        => Patch<ProjectConfiguration, ProjectConfiguration>($"projects/{projectId}", request, cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result> DeleteProject(
        Guid projectId,
        CancellationToken cancellationToken = default)
        => Delete($"projects/{projectId}", cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<TriggerResponse>> Trigger(
        string type,
        TriggerRequest request,
        CancellationToken cancellationToken = default)
        => Post<TriggerRequest, TriggerResponse>($"etl/trigger/{type}", request, cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<ProjectExecutionStatusNode>> GetExecutionStatus(
        Guid executionItemId,
        CancellationToken cancellationToken = default)
        => Get<ProjectExecutionStatusNode>($"etl/executions/{executionItemId}", cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result> CancelExecution(
        Guid executionItemId,
        CancellationToken cancellationToken = default)
        => Delete($"etl/executions/{executionItemId}", cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result> ApproveExecution(
        Guid executionItemId,
        CancellationToken cancellationToken = default)
        => Post($"etl/executions/{executionItemId}/approve", cancellationToken);
}
