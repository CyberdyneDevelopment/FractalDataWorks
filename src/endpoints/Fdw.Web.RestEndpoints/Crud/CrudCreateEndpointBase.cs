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
/// Abstract base class for resource creation endpoints.
/// Provides uniqueness checking (409), validation, creation (201), and error handling.
/// </summary>
/// <typeparam name="TCreateRequest">The create request type with the new resource's properties.</typeparam>
/// <typeparam name="TDetail">The detail DTO type returned after creation.</typeparam>
public abstract class CrudCreateEndpointBase<TCreateRequest, TDetail> : Endpoint<TCreateRequest, TDetail>
    where TCreateRequest : notnull, new()
    where TDetail : class
{
    /// <summary>Initializes a new instance of the <see cref="CrudCreateEndpointBase{TCreateRequest, TDetail}"/> class.</summary>
    protected CrudCreateEndpointBase(ILogger<CrudCreateEndpointBase<TCreateRequest, TDetail>> logger)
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
    /// Gets the write policy for this endpoint.
    /// </summary>
    protected virtual string WritePolicy => $"{ResourceName}:write";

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
    /// Gets the route for this endpoint. Defaults to "/{ResourceName}".
    /// </summary>
    protected virtual string Route => $"/{ResourceName}";

    /// <summary>
    /// Gets the endpoint summary for OpenAPI documentation.
    /// </summary>
    protected virtual string EndpointSummary => $"Create a new {ResourceName}";

    /// <summary>
    /// Gets the endpoint description for OpenAPI documentation.
    /// </summary>
    protected virtual string EndpointDescription => $"Creates a new {ResourceName} configuration.";

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected new ILogger<CrudCreateEndpointBase<TCreateRequest, TDetail>> Logger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Post(Route);
#if DEVELOP
        AllowAnonymous();
#else
        if (!ResourceDecidesAccess)
            Policies(WritePolicy);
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
    public override async Task HandleAsync(TCreateRequest req, CancellationToken ct)
    {
        
        try
        {
            var resourceName = GetResourceName(req);
            OnBeforeCreate(resourceName);

            // Check for duplicates
            var existsResult = await CheckExists(req, ct).ConfigureAwait(false);
            if (!existsResult.HasSucceeded(out var exists))
            {
                await SendErrorResponse(existsResult.PassUp(), "check existence", ct).ConfigureAwait(false);
                return;
            }

            if (exists)
            {
                OnAlreadyExists(resourceName);
                ThrowError(DuplicateMessage(req), 409);
                return;
            }

            // Run custom validation
            var validationResult = await ValidateCreate(req, ct).ConfigureAwait(false);
            if (!validationResult.IsSuccess)
            {
                await SendErrorResponse(validationResult, "validate", ct).ConfigureAwait(false);
                return;
            }

            // Perform creation
            var createResult = await Create(req, ct).ConfigureAwait(false);
            if (!createResult.HasSucceeded(out var create))
            {
                await SendErrorResponse(createResult.PassUp(), "create", ct).ConfigureAwait(false);
                return;
            }

            OnAfterCreate(resourceName);
            await SendCreatedResponse(create!, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not ValidationFailureException)
        {
            var msg = EndpointLogger<CrudCreateEndpointBase<TCreateRequest, TDetail>>.EndpointError(Logger, ex, GetType().Name);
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
    /// Extracts the resource name from the create request (for logging and duplicate checking).
    /// </summary>
    protected abstract string GetResourceName(TCreateRequest request);

    /// <summary>
    /// Checks whether a resource with the same name already exists. Return true for conflict.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<bool>> CheckExists(TCreateRequest request, CancellationToken ct);

    /// <summary>
    /// Gets the 409 body sent when <see cref="CheckExists"/> reports a conflict. Override when the
    /// generic wording doesn't name what actually collided — a duplicate that CheckExists already
    /// identified (a specific row, a specific value) reads better named than left generic.
    /// </summary>
    protected virtual string DuplicateMessage(TCreateRequest request) => $"A {ResourceName} with this name already exists";

    /// <summary>
    /// Performs the actual resource creation. Returns the created detail DTO.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<TDetail>> Create(TCreateRequest request, CancellationToken ct);

    /// <summary>
    /// Validates the create request beyond attribute-level validation.
    /// Override for custom business rules. Default returns success.
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Task<Result> ValidateCreate(TCreateRequest request, CancellationToken ct)
        => Task.FromResult<Result>(Result.Succeeded());

    /// <summary>
    /// Sends the 201 Created response. Override to customize (e.g., add Location header via CreatedAtAsync).
    /// </summary>
    protected virtual Task SendCreatedResponse(TDetail detail, CancellationToken ct)
        => Send.ResponseAsync(detail, 201, ct);

    /// <summary>
    /// Called before creation begins. Override for logging.
    /// </summary>
    protected virtual void OnBeforeCreate(string resourceName)
    {
    }

    /// <summary>
    /// Called when a duplicate is detected. Override for custom logging.
    /// </summary>
    protected virtual void OnAlreadyExists(string resourceName)
    {
    }

    /// <summary>
    /// Called after successful creation. Override for logging.
    /// </summary>
    protected virtual void OnAfterCreate(string resourceName)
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
}
