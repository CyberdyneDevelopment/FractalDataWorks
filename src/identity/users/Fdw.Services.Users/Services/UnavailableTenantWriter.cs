using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Users.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Users.Services;

/// <summary>
/// The tenant writer on a host that does not run the tenant service (FDW-4180), for example a single-tenant host that maps the sign-in and tenant
/// endpoints. Only the SQL multitenancy type implements <see cref="ITenantWriter"/>; without this a host that lacks it fails at start with no
/// service registered. Every call answers a failure; the SQL type's registration replaces this one where it is present.
/// </summary>
public sealed class UnavailableTenantWriter : ITenantWriter
{
    private readonly ILogger<UnavailableTenantWriter> _logger;

    /// <summary>Initializes a new instance of the <see cref="UnavailableTenantWriter"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public UnavailableTenantWriter(ILogger<UnavailableTenantWriter>? logger = null)
    {
        _logger = logger ?? NullLogger<UnavailableTenantWriter>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodes(62741)]
    public Task<Result<Guid>> Create(NewTenant tenant, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<Result<Guid>>(Failure.From(UnavailableWritersLog<UnavailableTenantWriter>.TenantWriterUnavailable(_logger, "made")));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(62741)]
    public Task<Result> Update(Guid tenantId, TenantChange change, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<Result>(Failure.From(UnavailableWritersLog<UnavailableTenantWriter>.TenantWriterUnavailable(_logger, "changed")));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(62741)]
    public Task<Result> Delete(Guid tenantId, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(UnavailableWritersLog<UnavailableTenantWriter>.TenantWriterUnavailable(_logger, "deleted")));

    /// <inheritdoc />
    [ReturnsResultCodes(62741)]
    public Task<Result> SetDeleted(Guid tenantId, bool isDeleted, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(UnavailableWritersLog<UnavailableTenantWriter>.TenantWriterUnavailable(_logger, "marked deleted or restored")));
}
