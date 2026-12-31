using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Dispatch;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Conventions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Web.Endpoints.Contracts;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Logging;
using FdwErrorResponse = Fdw.Web.RestEndpoints.Models.ErrorResponse;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.RestEndpoints.Base;

/// <summary>
/// Abstract base class for trigger-and-track endpoints.
/// Provides automatic routing, RBAC, rate limiting, execution tracking,
/// dry-run support, and optional operation dispatch.
/// </summary>
/// <typeparam name="TRequest">The trigger request type, must inherit from <see cref="TriggerOperationRequest"/>.</typeparam>
/// <remarks>
/// <para>
/// Mirrors the <see cref="Fdw.Web.RestEndpoints.Crud.CrudCreateEndpointBase{TCreateRequest, TDetail}"/>
/// pattern but for trigger-and-track workflows. Subclasses only need to specify
/// <see cref="ResourceName"/> and <see cref="ItemType"/>.
/// </para>
/// <para>
/// The trigger flow:
/// <list type="number">
/// <item><description>Generate correlation ID if not provided</description></item>
/// <item><description>If dry run, return 200 with preview info</description></item>
/// <item><description>Create execution item via <see cref="IExecutionTracker"/></description></item>
/// <item><description>Transition to Triggered state</description></item>
/// <item><description>Dispatch via <see cref="IOperationDispatcher"/> if registered</description></item>
/// <item><description>Return 201 Created with execution info</description></item>
/// </list>
/// </para>
/// </remarks>
public abstract class TriggerEndpointBase<TRequest> : Endpoint<TRequest, TriggerOperationResponse>
    where TRequest : TriggerOperationRequest, new()
{
    private readonly IExecutionTracker _tracker;
    private readonly IOperationDispatcher? _dispatcher;

    /// <summary>Initializes a new instance of the <see cref="TriggerEndpointBase{TRequest}"/> class.</summary>
    protected TriggerEndpointBase(ILogger<TriggerEndpointBase<TRequest>> logger, IExecutionTracker tracker, IOperationDispatcher? dispatcher = null)
    {
        Logger = logger;
        _tracker = tracker;
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// Gets the plural resource name used for routing and policy generation (e.g., "workflows", "pipelines").
    /// </summary>
    protected abstract string ResourceName { get; }

    /// <summary>Gets the documentation tag this endpoint appears under.</summary>
    /// <remarks>
    /// Derived from the resource, like the route and the policy beside it, rather than stated by
    /// each endpoint. Stated, it was the same string repeated for every endpoint over a resource -
    /// and a wrong route 404s where a wrong tag just drops the endpoint out of its group in the
    /// documentation, with nothing to say so.
    /// </remarks>
    protected virtual string EndpointTag => ResourceName;

    /// <summary>
    /// Gets the execution item type to create when triggering (e.g., ExecutionItemTypes.Workflow).
    /// </summary>
    protected abstract IExecutionItemType ItemType { get; }

    /// <summary>
    /// Gets the execute policy for this endpoint. Defaults to "{ResourceName}:execute".
    /// </summary>
    protected virtual string ExecutePolicy => $"{ResourceName}:execute";

    /// <summary>
    /// Gets the route for this endpoint. Defaults to "/{ResourceName}/{Name}/execute".
    /// </summary>
    protected virtual string Route => $"/{ResourceName}/{{Name}}/execute";

    /// <summary>
    /// Gets the endpoint summary for OpenAPI documentation.
    /// </summary>
    protected virtual string EndpointSummary => $"Trigger {ResourceName} execution";

    /// <summary>
    /// Gets the endpoint description for OpenAPI documentation.
    /// </summary>
    protected virtual string EndpointDescription =>
        $"Triggers a new {ResourceName} execution with optional parameters. Returns the execution ID for tracking.";

    /// <summary>
    /// Gets the logger instance. Resolved during HandleAsync.
    /// </summary>
    protected new ILogger<TriggerEndpointBase<TRequest>> Logger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Post(Route);
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ExecutePolicy);
#endif
        Throttle(hitLimit: 50, durationSeconds: 60);
        Summary(s =>
        {
            s.Summary = EndpointSummary;
            s.Description = EndpointDescription;
        });

        Description(x => x.WithTags(EndpointTag));

    ConfigureEndpoint();
    }

    /// <summary>
    /// Additional endpoint-specific configuration. Override for custom setup.
    /// </summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc/>
    [ConventionOverride(MaxMethodLines = 70)]
    public override async Task HandleAsync(TRequest req, CancellationToken ct)
    {
        
        try
        {
            var tracker = _tracker;

            // Validate request name
            if (string.IsNullOrWhiteSpace(req.Name))
            {
                var validationCode = OperationsResultCodes.ByName("TriggerValidationFailed");
                OnTriggerFailed(req.Name, "Name is required");
                await SendResultCodeResponse(validationCode, 400,
                    ResultDetails.Create("Reason", "Name is required"), ct).ConfigureAwait(false);
                return;
            }

            if (string.IsNullOrWhiteSpace(req.CorrelationId) || string.IsNullOrWhiteSpace(req.TriggerSource))
            {
                await RefuseMissingField(req, ct).ConfigureAwait(false);
                return;
            }

            var correlationId = req.CorrelationId;
            var triggerSource = req.TriggerSource;

            // Dry run: return 200 with preview info, no execution item created
            if (req.DryRun)
            {
                OnDryRun(req.Name, correlationId);
                await Send.OkAsync(new TriggerOperationResponse
                {
                    ExecutionId = Guid.Empty,
                    CorrelationId = correlationId,
                    State = "DryRun",
                    IsDryRun = true,
                    Message = $"Dry run successful. {ResourceName} '{req.Name}' would be triggered with correlation ID '{correlationId}'."
                }, ct).ConfigureAwait(false);
                return;
            }

            // Create execution item
            // The run belongs to the tenant RunTenantOf states (the caller's own unless the trigger states its run's); the tracker refuses an item
            // with none, with the empty tenant (FDW-7989), or with a tenant the caller may not change.
            var createResult = await tracker.CreateItem(
                ItemType,
                req.Name,
                RunTenantOf(req),
                subjectId: null,
                dueAt: null,
                parentId: null,
                correlationId: correlationId,
                triggerSource: triggerSource,
                parameters: (IReadOnlyDictionary<string, object?>?)req.Parameters,
                cancellationToken: ct).ConfigureAwait(false);

            // Why the tracker's own refusal is the answer (FDW-7989): its code says whose mistake it is. The empty tenant, no tenant and a tenant the
            // caller may not act in are the caller's (400); a store that cannot be written is not. A fixed 500 called every one a server error.
            if (!createResult.HasSucceeded(out var create))
            {
                // A cancel is no failed trigger (FDW-6830): it is not reported as one, and it answers as itself, 499, from the result's own type.
                if (createResult.IsFailure)
                {
                    OnTriggerFailed(req.Name, createResult.FailureReason().Message);
                }

                await Send.ResultAsync(ResultHttpStatusMapper.Answer(createResult, HttpContext)).ConfigureAwait(false);
                return;
            }

            var execution = create!;

            var problems = await Start(execution, req.Name, ct).ConfigureAwait(false);

            OnTriggerAccepted(req.Name, execution.Id, correlationId);

            // Return 201 Created with TriggerAccepted code
            await SendTriggerResponse(execution, correlationId, problems, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not ValidationFailureException)
        {
            var msg = EndpointLogger<TriggerEndpointBase<TRequest>>.EndpointError(Logger, ex, GetType().Name);
            await Send.ResultAsync(TypedResults.Json(new FdwErrorResponse
            {
                Code = msg.Code ?? EndpointPlaceholders.InternalErrorCode,
                Message = msg.Message,
                ReferenceId = HttpContext.TraceIdentifier,
                IsRetryable = false,
                Action = "Contact your administrator"
            }, statusCode: 500)).ConfigureAwait(false);
        }
    }

    // Moves the created execution to Triggered and dispatches it. The execution exists whatever happens here, so the answer stays 201 and carries what went wrong (FDW-10710).
    private async Task<IReadOnlyList<IGenericMessage>> Start(IExecutionItem execution, string name, CancellationToken ct)
    {
        var problems = new List<IGenericMessage>();
        var triggerResult = await _tracker.TransitionState(
            execution.Id,
            ExecutionStateTypes.Triggered,
            message: $"{ResourceName} triggered via API",
            actor: "API:TriggerEndpoint",
            cancellationToken: ct).ConfigureAwait(false);

        if (triggerResult.IsFailure)
        {
            var reason = triggerResult.FailureReason().Message;
            OnTriggerFailed(name, reason);
            problems.AddRange(triggerResult.Caused(WebRestEndpointsAnswerLog<TriggerEndpointBase<TRequest>>.ExecutionNotTriggered(Logger, execution.Id, ResourceName, name, reason)).Messages);
        }
        else if (triggerResult.IsCancelled)
        {
            // A cancel is no failed trigger (FDW-6830), but the caller is told of it.
            problems.AddRange(triggerResult.Caused(WebRestEndpointsAnswerLog<TriggerEndpointBase<TRequest>>.ExecutionTriggerCancelled(Logger, execution.Id, ResourceName, name)).Messages);
        }

        if (_dispatcher is null)
            return problems;

        var dispatchResult = await _dispatcher.Dispatch(execution, ct).ConfigureAwait(false);
        if (dispatchResult.IsFailure)
        {
            var reason = dispatchResult.FailureReason().Message;
            OnTriggerFailed(name, reason);
            problems.AddRange(dispatchResult.Caused(WebRestEndpointsAnswerLog<TriggerEndpointBase<TRequest>>.ExecutionNotDispatched(Logger, execution.Id, ResourceName, name, reason)).Messages);
        }
        else if (dispatchResult.IsCancelled)
        {
            problems.AddRange(dispatchResult.Caused(WebRestEndpointsAnswerLog<TriggerEndpointBase<TRequest>>.ExecutionDispatchCancelled(Logger, execution.Id, ResourceName, name)).Messages);
        }

        return problems;
    }

    /// <summary>
    /// Gets the tenant the triggered run belongs to, which its execution item is recorded in (FDW-7989).
    /// </summary>
    /// <param name="req">The trigger request.</param>
    /// <returns>The run's tenant, or <see langword="null"/> when there is none, which the tracker refuses.</returns>
    /// <remarks>
    /// The base answers the tenant the caller acts in, its token's <c>tenantId</c> claim. A trigger whose run belongs to another tenant than its caller
    /// states that tenant here: an event trigger called by a workload, say, whose run is the global tenant's. What it states is judged by the tracker
    /// all the same: the empty tenant is refused (OPERATIONS-21007), and so is a tenant the caller may not change (OPERATIONS-21006), so stating one
    /// widens nothing. A caller that acts in no tenant of its own (a workload whose token states none) is accepted only when the trigger acts as a
    /// tenant run of the run's tenant around the call, as the reference pipeline trigger does with its relayed view.
    /// </remarks>
    protected virtual Guid? RunTenantOf(TRequest req) => new ClaimsPrincipalAuthenticationContext(HttpContext.User).ActiveTenantId;

    // The caller states its own correlation id and trigger source; the endpoint makes up neither (FDW-3990).
    private async Task RefuseMissingField(TRequest req, CancellationToken ct)
    {
        var field = string.IsNullOrWhiteSpace(req.CorrelationId) ? nameof(req.CorrelationId) : nameof(req.TriggerSource);
        var reason = $"{field} is required";
        OnTriggerFailed(req.Name, reason);
        await SendResultCodeResponse(OperationsResultCodes.ByName("TriggerValidationFailed"), 400,
            ResultDetails.Create("Reason", reason), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Sends the 201 Created response. Override to customize (e.g., add Location header).
    /// </summary>
    /// <param name="execution">The execution created.</param>
    /// <param name="correlationId">The correlation ID of the trigger.</param>
    /// <param name="problems">What went wrong after the execution was created. The response shows the texts written for a client.</param>
    /// <param name="ct">The cancellation token.</param>
    protected virtual Task SendTriggerResponse(IExecutionItem execution, string correlationId, IReadOnlyList<IGenericMessage> problems, CancellationToken ct)
    {
        var acceptedCode = OperationsResultCodes.ByName("TriggerAccepted");
        return Send.ResponseAsync(new TriggerOperationResponse
        {
            ExecutionId = execution.Id,
            CorrelationId = correlationId,
            State = execution.State.Name,
            IsDryRun = false,
            Message = acceptedCode.Code,
            Warnings = [.. problems.OfType<IClientMessage>().Select(problem => problem.ClientText).Where(text => text.Length > 0)]
        }, 201, ct);
    }

    /// <summary>
    /// Sends an error response using an <see cref="IResultCode"/> for structured error reporting.
    /// </summary>
    /// <param name="resultCode">The operations result code describing the error.</param>
    /// <param name="statusCode">The HTTP status code to return.</param>
    /// <param name="details">Optional result details with parameters for the error.</param>
    /// <param name="ct">The cancellation token.</param>
    protected virtual Task SendResultCodeResponse(
        IResultCode resultCode, int statusCode, IResultDetails? details, CancellationToken ct)
    {
        return Send.ResultAsync(TypedResults.Json(new
            {
                Code = resultCode.Code,
                Error = resultCode.MessageTemplate,
                Details = details?.Data
            }, statusCode: statusCode)).WaitAsync(ct);
    }

    /// <summary>
    /// Called when a dry run is requested. Override for custom logging.
    /// </summary>
    protected virtual void OnDryRun(string name, string correlationId)
    {
    }

    /// <summary>
    /// Called when the trigger fails. Override for custom logging.
    /// </summary>
    protected virtual void OnTriggerFailed(string name, string error)
    {
    }

    /// <summary>
    /// Called after the trigger is accepted and the execution item is created. Override for custom logging or post-trigger logic.
    /// </summary>
    protected virtual void OnTriggerAccepted(string name, Guid executionId, string correlationId)
    {
    }
}
