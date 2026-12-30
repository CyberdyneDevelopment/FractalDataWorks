using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Resiliency.Clients.Abstractions;

/// <summary>
/// HTTP client interface for the FDW Resiliency service API.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IResiliencyClient
{
    /// <summary>
    /// Lists all configured resiliency policies.
    /// </summary>
    Task<Result<IReadOnlyList<ResiliencyPolicyDto>>> List(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a resiliency policy by its identifier.
    /// </summary>
    Task<Result<ResiliencyPolicyDto>> Get(
        Guid policyId,
        CancellationToken cancellationToken = default);
}
