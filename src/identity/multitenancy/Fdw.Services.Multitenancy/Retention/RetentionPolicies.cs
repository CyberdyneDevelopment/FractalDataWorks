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
using DeleteCommands = Fdw.Commands.Data.Extensions.Delete;
using UpdateCommands = Fdw.Commands.Data.Extensions.Update;

namespace Fdw.Services.Multitenancy;

/// <summary>
/// Reads and writes the retention policies of organizations, over the table named by <see cref="RetentionTables"/> (FDW-1575).
/// </summary>
/// <remarks>
/// An organization has at most one policy per document type; setting the policy of a type that has one changes it in place. Every method
/// first asks whether the caller holds the right for the organization (<see cref="RetentionScope"/>): reading needs <c>retention:read</c>,
/// changing needs <c>retention:write</c>.
/// </remarks>
public sealed class RetentionPolicies : IRetentionPolicies
{
    private readonly RetentionStore _store;
    private readonly IOrganizationScope _scope;
    private readonly IRetainedDocuments _documents;
    private readonly ILogger<RetentionPolicies> _logger;

    /// <summary>Initializes a new instance of the <see cref="RetentionPolicies"/> class.</summary>
    /// <param name="gateways">Supplies the configuration gateway of the tables.</param>
    /// <param name="tables">Names the store, path and tables retention is kept in.</param>
    /// <param name="organizations">Says whether the caller holds a right for an organization, and which tenant it is in.</param>
    /// <param name="documents">The application's documents, which say which start fields and end actions a policy may name.</param>
    /// <param name="logger">The logger.</param>
    public RetentionPolicies(
        IConfigurationGatewayProvider gateways, RetentionTables tables, IOrganizationScope organizations,
        IRetainedDocuments documents, ILogger<RetentionPolicies>? logger)
    {
        _documents = documents;
        _logger = logger ?? NullLogger<RetentionPolicies>.Instance;
        _store = new RetentionStore(gateways, tables, _logger.ForOwner<RetentionStore>());
        _scope = organizations;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<RetentionPolicy>>> List(Guid organizationId, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(RetentionScope.PolicyReadRight, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            return tenant.PassUp<IReadOnlyList<RetentionPolicy>>();
        }

        var rows = await Rows(tenantValue, organizationId, cancellationToken).ConfigureAwait(false);
        return !rows.HasSucceeded(out var rowsValue) || rowsValue is not { } found
            ? rows.PassUp<IReadOnlyList<RetentionPolicy>>()
            : Result<IReadOnlyList<RetentionPolicy>>.Succeeded([.. found.Select(Policy)]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<RetentionPolicy>> Set(
        Guid organizationId, NewRetentionPolicy policy, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(RetentionScope.PolicyWriteRight, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            return tenant.PassUp<RetentionPolicy>();
        }

        if (await Refused(tenantValue, organizationId, policy, cancellationToken).ConfigureAwait(false) is { IsSuccess: false } refused)
        {
            return refused.PassUp<RetentionPolicy>();
        }

        var rows = await Rows(tenantValue, organizationId, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is not { } found)
        {
            return rows.PassUp<RetentionPolicy>();
        }

        var existing = found.FirstOrDefault(row => string.Equals(row.DocumentType, policy.DocumentType, StringComparison.OrdinalIgnoreCase));
        var gateway = _store.Gateway();
        if (gateway.IsCancelled) return gateway.PassUp<RetentionPolicy>();

        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } resolved)
        {
            return gateway.Caused(RetentionLog<RetentionPolicies>.WriteFailed(_logger, What(policy.DocumentType, organizationId), gateway.CurrentMessage)).PassUp<RetentionPolicy>();
        }

        var id = existing is null ? Guid.CreateVersion7() : existing.Id;
        var written = await Save(resolved, tenantValue, organizationId, id, existing is null, policy, cancellationToken).ConfigureAwait(false);
        if (written.IsCancelled) return written.PassUp<RetentionPolicy>();

        if (written.IsFailure)
        {
            return written.Caused(RetentionLog<RetentionPolicies>.WriteFailed(_logger, What(policy.DocumentType, organizationId), written.CurrentMessage)).PassUp<RetentionPolicy>();
        }

        RetentionLog<RetentionPolicies>.PolicySet(_logger, policy.DocumentType, organizationId, policy.Years, policy.Months, policy.Days, policy.StartField, policy.EndAction);
        return Result<RetentionPolicy>.Succeeded(new RetentionPolicy(id, organizationId, policy.DocumentType, policy.Years, policy.Months, policy.Days, policy.StartField, policy.EndAction));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Remove(Guid organizationId, string documentType, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(RetentionScope.PolicyWriteRight, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
        {
            return tenant.PassUp();
        }

        var rows = await Rows(tenantValue, organizationId, cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is not { } found)
        {
            return rows.PassUp();
        }

        var existing = found.FirstOrDefault(row => string.Equals(row.DocumentType, documentType, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            return Failure.From(RetentionLog<RetentionPolicies>.PolicyNotFound(_logger, documentType, organizationId));
        }

        var gateway = _store.Gateway();
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (gateway.IsCancelled)
            return gateway.WithoutValue();

        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } resolved)
        {
            return gateway.Caused(RetentionLog<RetentionPolicies>.WriteFailed(_logger, What(documentType, organizationId), gateway.CurrentMessage)).PassUp();
        }

        var removed = await resolved.Execute<int>(
            DeleteCommands.From(_store.Tables.PolicyTable).DataStore(_store.Tables.DataStoreName).Path(_store.Tables.PathName).Where("Id", existing.Id).Build(),
            cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (removed.IsCancelled)
            return removed.WithoutValue();

        if (removed.IsFailure)
        {
            return removed.Caused(RetentionLog<RetentionPolicies>.WriteFailed(_logger, What(documentType, organizationId), removed.CurrentMessage)).PassUp();
        }

        RetentionLog<RetentionPolicies>.PolicyRemoved(_logger, existing.DocumentType, organizationId);
        return Result.Succeeded();
    }

    // Writes a new policy row, or the changed columns of the row a type already has.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<int>> Save(
        IConfigurationGateway gateway, Guid tenantId, Guid organizationId, Guid id, bool isNew, NewRetentionPolicy policy, CancellationToken cancellationToken)
        => isNew
            ? gateway.Execute<int>(
                Insert.Into<RetentionPolicyRow>(_store.Tables.PolicyTable).DataStore(_store.Tables.DataStoreName).Path(_store.Tables.PathName)
                    .Value(new RetentionPolicyRow
                    {
                        Id = id, TenantId = tenantId, OrganizationId = organizationId, DocumentType = policy.DocumentType,
                        PeriodYears = policy.Years, PeriodMonths = policy.Months, PeriodDays = policy.Days, StartField = policy.StartField, EndAction = policy.EndAction,
                    }),
                cancellationToken)
            : gateway.Execute<int>(
                UpdateCommands.In<RetentionPolicyUpdate>(_store.Tables.PolicyTable).DataStore(_store.Tables.DataStoreName).Path(_store.Tables.PathName)
                    .Where("Id", id)
                    .Value(new RetentionPolicyUpdate
                    {
                        PeriodYears = policy.Years, PeriodMonths = policy.Months, PeriodDays = policy.Days, StartField = policy.StartField, EndAction = policy.EndAction,
                    }),
                cancellationToken);

    private static string What(string documentType, Guid organizationId) => $"The retention policy for '{documentType}' of organization '{organizationId}'";

    private static RetentionPolicy Policy(RetentionPolicyRow row)
        => new(row.Id, row.OrganizationId, row.DocumentType, row.PeriodYears, row.PeriodMonths, row.PeriodDays, row.StartField, row.EndAction);

    // Why a policy is refused, or null when it can be kept: a blank name, or a period that is negative or empty.
    private static string? Refusal(NewRetentionPolicy policy)
    {
        if (string.IsNullOrWhiteSpace(policy.DocumentType) || string.IsNullOrWhiteSpace(policy.StartField) || string.IsNullOrWhiteSpace(policy.EndAction))
        {
            return "The document type, the field the period counts from and the end action are all required";
        }

        return PeriodRefusal(policy);
    }

    // The failure that says why a policy cannot be kept, or a success when it can: it is stated badly, or it names a start field or end action the
    // application does not offer (or the application cannot say what it offers).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Refused(
        Guid tenantId, Guid organizationId, NewRetentionPolicy policy, CancellationToken cancellationToken)
    {
        if (Refusal(policy) is { } refusal)
        {
            return Failure.From(RetentionLog<RetentionPolicies>.PolicyInvalid(_logger, refusal));
        }

        var offered = await _documents.Offers(tenantId, organizationId, cancellationToken).ConfigureAwait(false);
        if (!offered.HasSucceeded(out var offeredValue))
        {
            return offered.PassUp();
        }

        if (offeredValue is not { } offer)
        {
            return Failure.From(RetentionLog<RetentionPolicies>.PolicyInvalid(_logger, "the application did not say what it offers"));
        }

        return NotOffered(policy, offer) is { } notOffered
            ? Failure.From(RetentionLog<RetentionPolicies>.PolicyInvalid(_logger, notOffered))
            : Result.Succeeded();
    }

    // Why a policy names something the application does not offer, or null when it names only what is offered. A value the application
    // does not know is found here instead of when retention runs (a wrong end action) or never (a wrong start field leaves every document undated).
    private static string? NotOffered(NewRetentionPolicy policy, RetentionOffer offer)
    {
        if (!offer.StartFields.Contains(policy.StartField, StringComparer.OrdinalIgnoreCase))
        {
            return $"The start field '{policy.StartField}' is not offered; the choices are {Listed(offer.StartFields)}";
        }

        return offer.EndActions.Contains(policy.EndAction, StringComparer.OrdinalIgnoreCase)
            ? null
            : $"The end action '{policy.EndAction}' is not offered; the choices are {Listed(offer.EndActions)}";
    }

    private static string Listed(IReadOnlyList<string> offered) => string.Join(", ", offered.Select(value => $"'{value}'"));

    private static string? PeriodRefusal(NewRetentionPolicy policy)
    {
        if (policy.Years < 0 || policy.Months < 0 || policy.Days < 0)
        {
            return "A period cannot be negative";
        }

        return policy.Years + policy.Months + policy.Days == 0 ? "A period must be longer than zero" : null;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<IReadOnlyList<RetentionPolicyRow>>> Rows(Guid tenantId, Guid organizationId, CancellationToken cancellationToken)
        => _store.Rows<RetentionPolicyRow>(_store.Tables.PolicyTable, tenantId, organizationId, $"The retention policies of organization '{organizationId}'", cancellationToken);
}
