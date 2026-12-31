using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>Checks that the caller reaches a tenant, before a run's operational rows are read or written (FDW-10434).</summary>
/// <remarks>
/// The operational store has no row-level security, and the gateway of the host's own services checks no caller, so each service that uses it asks here first. The rule is the
/// execution tracker's, <see cref="IExecutionTenantScopes"/>. No caller reaches nothing.
/// </remarks>
public sealed class RunTenantReach
{
    private readonly IExecutionTenantScopes _scopes;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly ILogger<RunTenantReach> _logger;

    /// <summary>Initializes a new instance of the <see cref="RunTenantReach"/> class.</summary>
    /// <param name="scopes">The tenants a caller reaches.</param>
    /// <param name="authentication">The caller.</param>
    /// <param name="logger">The logger.</param>
    public RunTenantReach(IExecutionTenantScopes scopes, IAuthenticationContextAccessor authentication, ILogger<RunTenantReach>? logger = null)
    {
        _scopes = scopes;
        _authentication = authentication;
        _logger = logger ?? NullLogger<RunTenantReach>.Instance;
    }

    /// <summary>Gets a value indicating whether the caller is the system context.</summary>
    public bool IsSystem => _authentication.Current is { IsSystemContext: true };

    /// <summary>Checks a read.</summary>
    /// <param name="tenantId">The tenant of the rows.</param>
    /// <param name="operation">The operation, for the message.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Success, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> ToRead(Guid tenantId, string operation, CancellationToken cancellationToken = default)
        => Check(tenantId, operation, _scopes.ToReadItems, cancellationToken);

    /// <summary>Checks a write.</summary>
    /// <param name="tenantId">The tenant of the rows.</param>
    /// <param name="operation">The operation, for the message.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Success, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> ToChange(Guid tenantId, string operation, CancellationToken cancellationToken = default)
        => Check(tenantId, operation, _scopes.ToChangeItems, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Check(
        Guid tenantId, string operation, Func<IAuthenticationContext?, CancellationToken, Task<Result<ExecutionTenantScope>>> scopeOf, CancellationToken cancellationToken)
    {
        var scope = await scopeOf(_authentication.Current, cancellationToken).ConfigureAwait(false);
        if (!scope.HasSucceeded(out var scopeValue) || scopeValue is not { } reached)
            return scope.PassUp();

        return reached.Reaches(tenantId)
            ? Result.Succeeded()
            : Failure.From(RunTenantReachLog<RunTenantReach>.TenantNotReached(_logger, tenantId, operation));
    }
}
