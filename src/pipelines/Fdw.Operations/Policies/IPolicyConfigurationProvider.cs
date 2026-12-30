using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Operations.Policies;

/// <summary>The policy domain's configuration (FDW-9493): <c>workflow.Policy</c>, and each type's own table through the implementation provider its option registers.</summary>
public interface IPolicyConfigurationProvider
    : IDomainConfigurationProvider<IPolicyImplementationConfiguration>,
      IDomainMemberPageProvider<IPolicyImplementationConfiguration>
{
    /// <summary>Reads the tenant a policy belongs to.</summary>
    /// <param name="id">The policy's durable Id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The tenant; a failure when the policy or its tenant cannot be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<Guid>> TenantOf(Guid id, CancellationToken cancellationToken = default);
}
