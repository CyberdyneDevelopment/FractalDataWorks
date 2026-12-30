using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Clients.Models;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>
/// Replaces a policy (FDW-9493): its name, description and the whole of its type's configuration. A policy keeps its type: a request that states another type is refused
/// (<c>ImplementationChangeRefused</c>), since the rules that fire it were checked against what its type acts on.
/// </summary>
public abstract class UpdatePolicyEndpointBase : CrudUpdateEndpointBase<PolicyPayload, PolicyPayload>
{
    private readonly IPolicyConfigurationProvider _policies;

    /// <summary>Initializes a new instance of the <see cref="UpdatePolicyEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="policies">The policies.</param>
    protected UpdatePolicyEndpointBase(ILogger<UpdatePolicyEndpointBase> logger, IPolicyConfigurationProvider policies)
        : base(logger)
    {
        _policies = policies;
    }

    /// <inheritdoc />
    protected override string ResourceName => "policies";

    /// <inheritdoc />
    protected override string WritePolicy => "evaluations:write";

    /// <inheritdoc />
    protected override string Route => "/policies/{Id}";

    /// <inheritdoc />
    protected override string EndpointSummary => "Replace a policy";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Replaces the policy with the Id: its name, description and the whole of its type's configuration. The type is kept; a request that states another is refused.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(PolicyPayload request) => request.Id.ToString("D");

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<PolicyPayload?>> FindForUpdate(PolicyPayload request, CancellationToken ct) =>
        PolicyReads.Find(_policies, request.Id, Logger, ct);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<PolicyPayload>> Update(PolicyPayload request, PolicyPayload existing, CancellationToken ct)
    {
        if (!string.Equals(request.Type, existing.Type, StringComparison.Ordinal))
        {
            return Failure.From(
                OperationsResultCodes.ByName("ImplementationChangeRefused"),
                Logger,
                ResultDetails.Create().With("Name", existing.Name).With("Type", existing.Type).With("RequestedType", request.Type));
        }

        var type = PolicyMapper.TypeOf(request, Logger);
        if (!type.HasSucceeded(out var typeValue) || typeValue is not { } policyType)
        {
            return type.PassUp<PolicyPayload>();
        }

        var built = PolicyMapper.ToConfiguration(request, policyType, existing.Id, Logger);
        if (!built.HasSucceeded(out var builtValue) || builtValue is not { } configuration)
        {
            return built.PassUp<PolicyPayload>();
        }

        var checkedByType = await policyType.Check(configuration, HttpContext.RequestServices, Logger, ct).ConfigureAwait(false);
        if (!checkedByType.IsSuccess)
        {
            return checkedByType.PassUp<PolicyPayload>();
        }

        PolicyEndpointLog<CrudUpdateEndpointBase<PolicyPayload, PolicyPayload>>.Replacing(Logger, existing.Id, request.Name);
        var saved = await _policies.Update(configuration, PolicyDomain.Name, policyType.Name, request.Name, ct).ConfigureAwait(false);
        return !saved.IsSuccess
            ? saved.PassUp<PolicyPayload>()
            : await PolicyReads.Read(_policies, request.Name, Logger, ct).ConfigureAwait(false);
    }
}
