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
/// The organization writer on a host that does not run the tenant service (FDW-4180); see <see cref="UnavailableTenantWriter"/>. Every call answers
/// a failure; the SQL multitenancy type's registration replaces this one where it is present.
/// </summary>
public sealed class UnavailableOrganizationWriter : IOrganizationWriter
{
    private readonly ILogger<UnavailableOrganizationWriter> _logger;

    /// <summary>Initializes a new instance of the <see cref="UnavailableOrganizationWriter"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public UnavailableOrganizationWriter(ILogger<UnavailableOrganizationWriter>? logger = null)
    {
        _logger = logger ?? NullLogger<UnavailableOrganizationWriter>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodes(62742)]
    public Task<Result<Guid>> Create(NewOrganization organization, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<Result<Guid>>(Failure.From(UnavailableWritersLog<UnavailableOrganizationWriter>.OrganizationWriterUnavailable(_logger, "made")));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> CheckParts(NewOrganization organization, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(UnavailableWritersLog<UnavailableOrganizationWriter>.OrganizationWriterUnavailable(_logger, "made")));

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Remove(NewOrganization organization, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(UnavailableWritersLog<UnavailableOrganizationWriter>.OrganizationWriterUnavailable(_logger, "removed")));

    /// <inheritdoc />
    [ReturnsResultCodes(62742)]
    public Task<Result> Update(Guid organizationId, OrganizationChange change, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<Result>(Failure.From(UnavailableWritersLog<UnavailableOrganizationWriter>.OrganizationWriterUnavailable(_logger, "changed")));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(62742)]
    public Task<Result> Delete(Guid organizationId, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(UnavailableWritersLog<UnavailableOrganizationWriter>.OrganizationWriterUnavailable(_logger, "deleted")));

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> DeleteAll(Guid tenantId, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(UnavailableWritersLog<UnavailableOrganizationWriter>.OrganizationWriterUnavailable(_logger, "deleted")));
}
