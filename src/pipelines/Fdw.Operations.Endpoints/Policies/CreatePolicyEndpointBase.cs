using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Clients.Models;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>
/// Creates a policy (FDW-9493) of a type, with the type's configuration. What cannot act is refused before anything is stored: a type that does not exist, a configuration that
/// is not the type's, one its validator refuses, and one the type's own check refuses (an Alert recipient the platform does not send to, a notification rule that does not exist).
/// </summary>
public abstract class CreatePolicyEndpointBase : CrudCreateEndpointBase<PolicyPayload, PolicyPayload>
{
    private readonly IPolicyConfigurationProvider _policies;

    /// <summary>Initializes a new instance of the <see cref="CreatePolicyEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="policies">The policies.</param>
    protected CreatePolicyEndpointBase(ILogger<CreatePolicyEndpointBase> logger, IPolicyConfigurationProvider policies)
        : base(logger)
    {
        _policies = policies;
    }

    /// <inheritdoc />
    protected override string ResourceName => "policies";

    /// <inheritdoc />
    protected override string WritePolicy => "evaluations:write";

    /// <inheritdoc />
    protected override string EndpointSummary => "Create a policy";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Creates a policy: what a rule of an evaluation does when it fires. The type is one of GET /policies/types; the configuration is that type's, a JSON object of the fields it declares ({} for a type that takes none). A rule fires the policy by its Id.";

    /// <inheritdoc />
    protected override string GetResourceName(PolicyPayload request) => request.Name;

    /// <inheritdoc />
    protected override async Task<IGenericResult<bool>> CheckExists(PolicyPayload request, CancellationToken ct)
    {
        var existing = await _policies.Get(request.Name, ct).ConfigureAwait(false);
        return existing.IsFailure ? existing.ToNewResult<bool>() : GenericResult<bool>.Success(existing.Value is not null);
    }

    /// <inheritdoc />
    protected override async Task<IGenericResult<PolicyPayload>> Create(PolicyPayload request, CancellationToken ct)
    {
        var type = PolicyMapper.TypeOf(request, Logger);
        if (type.IsFailure || type.Value is not { } policyType)
        {
            return type.ToNewResult<PolicyPayload>();
        }

        var built = PolicyMapper.ToConfiguration(request, policyType, Guid.CreateVersion7(), Logger);
        if (built.IsFailure || built.Value is not { } configuration)
        {
            return built.ToNewResult<PolicyPayload>();
        }

        var checkedByType = await policyType.Check(configuration, HttpContext.RequestServices, Logger, ct).ConfigureAwait(false);
        if (checkedByType.IsFailure)
        {
            return checkedByType.ToNewResult<PolicyPayload>();
        }

        PolicyEndpointLog.Creating(Logger, policyType.Name, request.Name);
        var saved = await _policies.Create(configuration, PolicyDomain.Name, policyType.Name, request.Name, ct).ConfigureAwait(false);
        return saved.IsFailure
            ? saved.ToNewResult<PolicyPayload>()
            : await PolicyReads.Read(_policies, request.Name, Logger, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override Task SendCreatedResponse(PolicyPayload detail, CancellationToken ct) => Send.ResponseAsync(detail, 201, ct);
}
