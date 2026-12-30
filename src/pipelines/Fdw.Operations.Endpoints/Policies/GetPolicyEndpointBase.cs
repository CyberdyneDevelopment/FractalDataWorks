using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Clients.Models;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>Reads a policy by its Id (FDW-9493), with its type's configuration.</summary>
public abstract class GetPolicyEndpointBase : CrudGetEndpointBase<PolicyIdRequest, PolicyPayload>
{
    private readonly IPolicyConfigurationProvider _policies;

    /// <summary>Initializes a new instance of the <see cref="GetPolicyEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="policies">The policies.</param>
    protected GetPolicyEndpointBase(ILogger<GetPolicyEndpointBase> logger, IPolicyConfigurationProvider policies)
        : base(logger)
    {
        _policies = policies;
    }

    /// <inheritdoc />
    protected override string ResourceName => "policies";

    /// <inheritdoc />
    protected override string ReadPolicy => "evaluations:read";

    /// <inheritdoc />
    protected override string Route => "/policies/{Id}";

    /// <inheritdoc />
    protected override string EndpointSummary => "Get a policy";

    /// <inheritdoc />
    protected override string EndpointDescription => "The policy with the Id: its name, description, type and the type's configuration, as GET /policies/types declares its fields.";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(PolicyIdRequest request) => request.Id.ToString("D");

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result<PolicyPayload?>> FindByIdentifier(PolicyIdRequest request, CancellationToken ct) =>
        PolicyReads.Find(_policies, request.Id, Logger, ct);
}
