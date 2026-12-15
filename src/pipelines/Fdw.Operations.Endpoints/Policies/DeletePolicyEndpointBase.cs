using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>
/// Deletes a policy (FDW-9493). A policy a rule still fires is not deleted (<c>PolicyInUse</c>): the rule would fire nothing. GET /policies/{Id}/usages says which rules.
/// </summary>
public abstract class DeletePolicyEndpointBase : CrudDeleteEndpointBase<PolicyIdRequest>
{
    private readonly IPolicyConfigurationProvider _policies;
    private readonly IEvaluationConfigurationProvider _evaluations;

    /// <summary>Initializes a new instance of the <see cref="DeletePolicyEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="policies">The policies.</param>
    /// <param name="evaluations">The evaluations, read for the rules that fire the policy.</param>
    protected DeletePolicyEndpointBase(ILogger<DeletePolicyEndpointBase> logger, IPolicyConfigurationProvider policies, IEvaluationConfigurationProvider evaluations)
        : base(logger)
    {
        _policies = policies;
        _evaluations = evaluations;
    }

    /// <inheritdoc />
    protected override string ResourceName => "policies";

    /// <inheritdoc />
    protected override string DeletePolicy => "evaluations:write";

    /// <inheritdoc />
    protected override string Route => "/policies/{Id}";

    /// <inheritdoc />
    protected override string EndpointSummary => "Delete a policy";

    /// <inheritdoc />
    protected override string EndpointDescription => "Deletes the policy with the Id. A policy a rule of an evaluation still fires is refused (409); GET /policies/{Id}/usages says which rules.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(PolicyIdRequest request) => request.Id.ToString("D");

    /// <inheritdoc />
    /// <remarks>A policy Id no policy has is refused with <c>PolicyNotFound</c> (OPS-31010) through the result mapper, as the read of it is.</remarks>
    protected override async Task<IGenericResult<bool>> CheckExistsForDelete(PolicyIdRequest request, CancellationToken ct)
    {
        var existing = await _policies.Get(request.Id, ct).ConfigureAwait(false);
        if (existing.IsFailure)
        {
            return existing.ToNewResult<bool>();
        }

        return existing.Value is null ? PolicyReads.NotFound(request.Id, Logger).ToNewResult<bool>() : GenericResult<bool>.Success(true);
    }

    /// <inheritdoc />
    protected override async Task<IGenericResult> ValidateDelete(PolicyIdRequest request, CancellationToken ct)
    {
        var usages = await PolicyReads.Usages(_evaluations, request.Id, Logger, ct).ConfigureAwait(false);
        if (usages.IsFailure || usages.Value is not { } rules)
        {
            return usages;
        }

        return rules.Count == 0
            ? GenericResult.Success()
            : GenericResult.Failure(
                OperationsResultCodes.ByName("PolicyInUse"),
                Logger,
                ResultDetails.Create().With("PolicyId", request.Id).With("Rules", string.Join(", ", rules.Select(rule => $"{rule.EvaluationName} rule {rule.RuleNumber}"))));
    }

    /// <inheritdoc />
    protected override Task<IGenericResult> Delete(PolicyIdRequest request, CancellationToken ct)
    {
        PolicyEndpointLog.Deleting(Logger, request.Id);
        return _policies.Delete(request.Id, ct);
    }
}
