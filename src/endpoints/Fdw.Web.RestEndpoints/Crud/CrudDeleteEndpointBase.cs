using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Web.RestEndpoints.Logging;
using FdwErrorResponse = Fdw.Web.RestEndpoints.Models.ErrorResponse;

namespace Fdw.Web.RestEndpoints.Crud;

/// <summary>
/// Abstract base class for resource deletion endpoints.
/// Provides existence checking (404), pre-delete validation, deletion (204), and error handling.
/// </summary>
/// <typeparam name="TRequest">The request type containing the resource identifier.</typeparam>
public abstract class CrudDeleteEndpointBase<TRequest> : Endpoint<TRequest, object>
    where TRequest : notnull, new()
{
    /// <summary>Initializes a new instance of the <see cref="CrudDeleteEndpointBase{TRequest}"/> class.</summary>
    protected CrudDeleteEndpointBase(ILogger<CrudDeleteEndpointBase<TRequest>> logger)
    {
        Logger = logger;
    }

    /// <summary>
    /// Gets the plural resource name used for routing and policy generation.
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
    /// Gets the delete policy for this endpoint.
    /// </summary>
    protected virtual string DeletePolicy => $"{ResourceName}:delete";

    /// <summary>
    /// Gets whether the resource this endpoint acts on decides who may use it, instead of a platform permission.
    /// </summary>
    /// <remarks>
    /// When true the endpoint requires only a signed-in caller, and the endpoint itself asks the
    /// resource's own access policy. A workspace is the case this exists for: ownership, an
    /// in-effect membership or a platform permission can each grant access to one, so the platform
    /// permission cannot be the gate in front of it (FDW-936). False keeps the platform permission
    /// as the gate, which is what every other resource does.
    /// </remarks>
    protected virtual bool ResourceDecidesAccess => false;

    /// <summary>
    /// Gets the route for this endpoint. Defaults to "/{ResourceName}/{Name}".
    /// </summary>
    protected virtual string Route => $"/{ResourceName}/{{Name}}";

    /// <summary>
    /// Gets the endpoint summary for OpenAPI documentation.
    /// </summary>
    protected virtual string EndpointSummary => $"Delete a {ResourceName}";

    /// <summary>
    /// Gets the endpoint description for OpenAPI documentation.
    /// </summary>
    protected virtual string EndpointDescription => $"Deletes a {ResourceName} configuration.";

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected new ILogger<CrudDeleteEndpointBase<TRequest>> Logger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Delete(Route);
#if DEVELOP
        AllowAnonymous();
#else
        if (!ResourceDecidesAccess)
            Policies(DeletePolicy);
#endif
        Summary(s =>
        {
            s.Summary = EndpointSummary;
            s.Description = EndpointDescription;
        });

        Description(x => x.WithTags(EndpointTag));

    ConfigureEndpoint();
    }

    /// <summary>
    /// Additional endpoint-specific configuration.
    /// </summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(TRequest req, CancellationToken ct)
    {
        
        try
        {
            var identifier = GetResourceIdentifier(req);

            if (CrudResourceIdentifier.NamesNothing(identifier))
            {
                await Send.ResultAsync(TypedResults.Json(new Microsoft.AspNetCore.Mvc.ProblemDetails
                {
                    Status = 400,
                    Title = "Missing identifier",
                    Detail = $"No {ResourceName} identifier was supplied.",
                    Instance = HttpContext.Request.Path.HasValue ? HttpContext.Request.Path.Value : null,
                }, statusCode: 400)).ConfigureAwait(false);
                return;
            }
            OnBeforeDelete(identifier);

            // Check existence
            var existsResult = await CheckExistsForDelete(req, ct).ConfigureAwait(false);
            if (!existsResult.HasSucceeded(out var exists))
            {
                await SendErrorResponse(existsResult.PassUp(), "find", ct).ConfigureAwait(false);
                return;
            }

            if (!exists)
            {
                OnNotFound(identifier);
                await Send.ResultAsync(TypedResults.Json(NotFoundProblem($"{ResourceName} '{identifier}' was not found."), statusCode: 404)).ConfigureAwait(false);
                return;
            }

            // Pre-delete validation (e.g., check for dependent resources)
            var validationResult = await ValidateDelete(req, ct).ConfigureAwait(false);
            if (!validationResult.IsSuccess)
            {
                await SendErrorResponse(validationResult, "validate", ct).ConfigureAwait(false);
                return;
            }

            // Perform deletion
            var deleteResult = await Delete(req, ct).ConfigureAwait(false);
            if (!deleteResult.IsSuccess)
            {
                await SendErrorResponse(deleteResult, "delete", ct).ConfigureAwait(false);
                return;
            }

            OnAfterDelete(identifier);
            await Send.NoContentAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            var msg = EndpointLogger<CrudDeleteEndpointBase<TRequest>>.EndpointError(Logger, ex, GetType().Name);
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

    /// <summary>
    /// Extracts the human-readable resource identifier from the request.
    /// </summary>
    protected abstract string GetResourceIdentifier(TRequest request);

    /// <summary>
    /// Checks whether the resource exists. Return true if it exists (can be deleted).
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<bool>> CheckExistsForDelete(TRequest request, CancellationToken ct);

    /// <summary>
    /// Performs the actual deletion.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result> Delete(TRequest request, CancellationToken ct);

    /// <summary>
    /// Validates that the resource can be safely deleted (e.g., no dependent resources).
    /// Override to add referential integrity checks. Default returns success.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Task<Result> ValidateDelete(TRequest request, CancellationToken ct)
        => Task.FromResult<Result>(Result.Succeeded());

    /// <summary>
    /// Called before the delete operation. Override for logging.
    /// </summary>
    protected virtual void OnBeforeDelete(string identifier)
    {
    }

    /// <summary>
    /// Called when the resource to delete is not found. Override for logging.
    /// </summary>
    protected virtual void OnNotFound(string identifier)
    {
    }

    /// <summary>
    /// Called after successful deletion. Override for logging.
    /// </summary>
    protected virtual void OnAfterDelete(string identifier)
    {
    }

    /// <summary>
    /// Sends an error response for failed operations.
    /// </summary>
    protected virtual Task SendErrorResponse(Result result, string operation, CancellationToken ct)
    {
        var (statusCode, errorResponse) = ResultHttpStatusMapper.Map(result, HttpContext);
        return Send.ResultAsync(TypedResults.Json(errorResponse, statusCode: statusCode)).WaitAsync(ct);
    }

    /// <summary>Builds the RFC 7807 body for a resource that does not exist.</summary>
    /// <param name="detail">What was looked for.</param>
    /// <returns>The problem.</returns>
    /// <remarks>
    /// Why not an anonymous object: this branch answered 404 with {errorCode, messages[]} while every
    /// other failure from the same endpoint went through ResultHttpStatusMapper and came back as
    /// ProblemDetails. One endpoint, two error shapes, decided by which branch fired.
    /// </remarks>
    private Microsoft.AspNetCore.Mvc.ProblemDetails NotFoundProblem(string detail)
    {
        var problem = new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = 404,
            Title = "Not found",
            Detail = detail,
            Instance = HttpContext.Request.Path.HasValue ? HttpContext.Request.Path.Value : null,
        };

        problem.Extensions["code"] = "NotFound";
        problem.Extensions["referenceId"] = HttpContext.TraceIdentifier;
        problem.Extensions["isRetryable"] = false;
        return problem;
    }
}
