using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Extensions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using UpdateCommands = Fdw.Commands.Data.Extensions.Update;

namespace Fdw.Services.Multitenancy;

/// <summary>
/// Reads and writes the legal holds of organizations' documents, over the table named by <see cref="RetentionTables"/> (FDW-1575).
/// </summary>
/// <remarks>
/// A document has at most one standing hold. Lifting a hold writes who lifted it and when, and keeps the row as the record of the hold.
/// Every method first asks whether the caller holds the right for the organization (<see cref="RetentionScope"/>): reading needs
/// <c>legal-holds:read</c>, placing and lifting need <c>legal-holds:write</c>.
/// </remarks>
public sealed class LegalHolds : ILegalHolds
{
    private readonly RetentionStore _store;
    private readonly IOrganizationScope _scope;
    private readonly ILogger<LegalHolds> _logger;

    /// <summary>Initializes a new instance of the <see cref="LegalHolds"/> class.</summary>
    /// <param name="gateways">Supplies the configuration gateway of the tables.</param>
    /// <param name="tables">Names the store, path and tables retention is kept in.</param>
    /// <param name="organizations">Says whether the caller holds a right for an organization, and which tenant it is in.</param>
    /// <param name="logger">The logger.</param>
    public LegalHolds(
        IConfigurationGatewayProvider gateways, RetentionTables tables, IOrganizationScope organizations,
        ILogger<LegalHolds>? logger)
    {
        _logger = logger ?? NullLogger<LegalHolds>.Instance;
        _store = new RetentionStore(gateways, tables, _logger.ForOwner<RetentionStore>());
        _scope = organizations;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<LegalHold>>> List(Guid organizationId, bool heldOnly, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(RetentionScope.HoldReadRight, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            return tenant.PassUp<IReadOnlyList<LegalHold>>();
        }

        var rows = await Rows(tenantValue, organizationId, cancellationToken).ConfigureAwait(false);
        return !rows.HasSucceeded(out var rowsValue) || rowsValue is not { } found
            ? rows.PassUp<IReadOnlyList<LegalHold>>()
            : Result<IReadOnlyList<LegalHold>>.Succeeded([.. found.Select(Hold).Where(hold => !heldOnly || hold.IsHeld).OrderByDescending(hold => hold.PlacedAt)]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<LegalHold>> Place(
        Guid organizationId, string documentId, string reason, string placedBy, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(RetentionScope.HoldWriteRight, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            return tenant.PassUp<LegalHold>();
        }

        if (string.IsNullOrWhiteSpace(documentId) || string.IsNullOrWhiteSpace(reason) || string.IsNullOrWhiteSpace(placedBy))
        {
            return Failure.From(RetentionLog<LegalHolds>.HoldInvalid(_logger, "The document, the reason and who places the hold are all required"));
        }

        var rows = await Rows(tenantValue, organizationId, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is not { } found)
        {
            return rows.PassUp<LegalHold>();
        }

        if (found.Any(row => Standing(row, documentId)))
        {
            return Failure.From(RetentionLog<LegalHolds>.AlreadyHeld(_logger, documentId, organizationId));
        }

        var gateway = _store.Gateway();
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (gateway.IsCancelled)
            return gateway.PassUp<LegalHold>();

        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } resolved)
        {
            return gateway.Caused(RetentionLog<LegalHolds>.WriteFailed(_logger, What(documentId, organizationId), gateway.CurrentMessage)).PassUp<LegalHold>();
        }

        var row = new LegalHoldRow
        {
            Id = Guid.CreateVersion7(), TenantId = tenantValue, OrganizationId = organizationId, DocumentId = documentId, Reason = reason,
            PlacedBy = placedBy, PlacedAt = DateTimeOffset.UtcNow,
        };
        var written = await resolved.Execute<int>(
            Insert.Into<LegalHoldRow>(_store.Tables.HoldTable).DataStore(_store.Tables.DataStoreName).Path(_store.Tables.PathName).Value(row),
            cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (written.IsCancelled)
            return written.PassUp<LegalHold>();

        if (written.IsFailure)
        {
            return written.Caused(RetentionLog<LegalHolds>.WriteFailed(_logger, What(documentId, organizationId), written.CurrentMessage)).PassUp<LegalHold>();
        }

        RetentionLog<LegalHolds>.HoldPlaced(_logger, documentId, organizationId);
        return Result<LegalHold>.Succeeded(Hold(row));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<LegalHold>> Lift(
        Guid organizationId, string documentId, string liftedBy, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(RetentionScope.HoldWriteRight, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            return tenant.PassUp<LegalHold>();
        }

        if (string.IsNullOrWhiteSpace(liftedBy))
        {
            return Failure.From(RetentionLog<LegalHolds>.HoldInvalid(_logger, "Who lifts the hold is required"));
        }

        var rows = await Rows(tenantValue, organizationId, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is not { } found)
        {
            return rows.PassUp<LegalHold>();
        }

        var standing = found.FirstOrDefault(row => Standing(row, documentId));
        if (standing is null)
        {
            return Failure.From(RetentionLog<LegalHolds>.HoldNotFound(_logger, documentId, organizationId));
        }

        var gateway = _store.Gateway();
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (gateway.IsCancelled)
            return gateway.PassUp<LegalHold>();

        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } resolved)
        {
            return gateway.Caused(RetentionLog<LegalHolds>.WriteFailed(_logger, What(documentId, organizationId), gateway.CurrentMessage)).PassUp<LegalHold>();
        }

        var lifted = new LegalHoldLiftUpdate { LiftedBy = liftedBy, LiftedAt = DateTimeOffset.UtcNow };
        var written = await resolved.Execute<int>(
            UpdateCommands.In<LegalHoldLiftUpdate>(_store.Tables.HoldTable).DataStore(_store.Tables.DataStoreName).Path(_store.Tables.PathName)
                .Where("Id", standing.Id).Value(lifted),
            cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (written.IsCancelled)
            return written.PassUp<LegalHold>();

        if (written.IsFailure)
        {
            return written.Caused(RetentionLog<LegalHolds>.WriteFailed(_logger, What(documentId, organizationId), written.CurrentMessage)).PassUp<LegalHold>();
        }

        RetentionLog<LegalHolds>.HoldLifted(_logger, documentId, organizationId);
        return Result<LegalHold>.Succeeded(Hold(standing) with { LiftedBy = lifted.LiftedBy, LiftedAt = lifted.LiftedAt });
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ISet<string>>> HeldDocuments(Guid organizationId, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(RetentionScope.HoldReadRight, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            return tenant.PassUp<ISet<string>>();
        }

        var rows = await Rows(tenantValue, organizationId, cancellationToken).ConfigureAwait(false);
        return !rows.HasSucceeded(out var rowsValue) || rowsValue is not { } found
            ? rows.PassUp<ISet<string>>()
            : Result<ISet<string>>.Succeeded(new HashSet<string>(found.Where(row => row.LiftedAt is null).Select(row => row.DocumentId), StringComparer.Ordinal));
    }

    private static string What(string documentId, Guid organizationId) => $"The legal hold on document '{documentId}' of organization '{organizationId}'";

    private static bool Standing(LegalHoldRow row, string documentId)
        => row.LiftedAt is null && string.Equals(row.DocumentId, documentId, StringComparison.Ordinal);

    private static LegalHold Hold(LegalHoldRow row)
        => new(row.Id, row.OrganizationId, row.DocumentId, row.Reason, row.PlacedBy, row.PlacedAt, row.LiftedBy, row.LiftedAt);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<IReadOnlyList<LegalHoldRow>>> Rows(Guid tenantId, Guid organizationId, CancellationToken cancellationToken)
        => _store.Rows<LegalHoldRow>(_store.Tables.HoldTable, tenantId, organizationId, $"The legal holds of organization '{organizationId}'", cancellationToken);
}
