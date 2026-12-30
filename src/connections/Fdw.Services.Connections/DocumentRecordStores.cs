using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Records;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Connections.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections;

/// <summary>
/// Finds an organization's document records (FDW-3673) the way <see cref="DocumentStores"/> finds its files: its assignment in force for the
/// purpose <c>DocumentRecords</c> names a grant its tenant holds, and the grant names the DocumentRecord connection.
/// </summary>
/// <remarks>
/// Every step that finds nothing is a refusal naming the organization: no assignment, a grant that is gone, a connection that cannot be opened
/// as a DocumentRecord connection, or one that does not fit the purpose. There is no other connection to fall back to.
/// A connection the host declares goes before a stored one of the same name (FDW-10425). One the host does not list for document records is refused,
/// and the stored one is not tried.
/// </remarks>
public sealed class DocumentRecordStores : IDocumentRecordStores
{
    private const string Purpose = "DocumentRecords";

    private readonly IConnectionAssignmentConfigurationProvider _assignments;
    private readonly IConnectionGrantConfigurationProvider _grants;
    private readonly IDocumentRecordConnectionProvider _connections;
    private readonly IDeclaredDocumentRecordConnectionProvider? _declared;
    private readonly IReadOnlyList<ILinkTargetSource> _linkTargetSources;
    private readonly ILoggerFactory? _loggerFactory;
    private readonly ILogger<DocumentRecordStores> _logger;

    /// <summary>Initializes a new instance of the <see cref="DocumentRecordStores"/> class with no link target sources, as in FDW 1.8.0.</summary>
    /// <remarks>FDW 1.8.0 asked only each store's connection where a link's target stands, which is the same as no source. This keeps that form (FDW 1.8.1 Breaking list); a caller that wants the owning packages' kinds passes their sources.</remarks>
    /// <param name="assignments">Reads the connection each organization is assigned.</param>
    /// <param name="grants">Reads the connections granted to tenants.</param>
    /// <param name="connections">Opens the granted connection as a DocumentRecord connection.</param>
    /// <param name="loggerFactory">Creates the logger of each store.</param>
    /// <param name="logger">The logger.</param>
    public DocumentRecordStores(
        IConnectionAssignmentConfigurationProvider assignments,
        IConnectionGrantConfigurationProvider grants,
        IDocumentRecordConnectionProvider connections,
        ILoggerFactory? loggerFactory,
        ILogger<DocumentRecordStores>? logger)
        : this(assignments, grants, connections, [], loggerFactory, logger)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DocumentRecordStores"/> class.</summary>
    /// <param name="assignments">Reads the connection each organization is assigned.</param>
    /// <param name="grants">Reads the connections granted to tenants.</param>
    /// <param name="connections">Opens the granted connection as a DocumentRecord connection.</param>
    /// <param name="linkTargetSources">The link target sources the owning packages registered (FDW-8979); each store answers a link's target through them as well as through its connection.</param>
    /// <param name="loggerFactory">Creates the logger of each store.</param>
    /// <param name="logger">The logger.</param>
    public DocumentRecordStores(
        IConnectionAssignmentConfigurationProvider assignments,
        IConnectionGrantConfigurationProvider grants,
        IDocumentRecordConnectionProvider connections,
        IEnumerable<ILinkTargetSource> linkTargetSources,
        ILoggerFactory? loggerFactory,
        ILogger<DocumentRecordStores>? logger)
    {
        _assignments = assignments;
        _grants = grants;
        _connections = connections;
        _linkTargetSources = [.. linkTargetSources];
        _loggerFactory = loggerFactory;
        _logger = logger ?? NullLogger<DocumentRecordStores>.Instance;
    }

    /// <summary>Initializes a new instance of the <see cref="DocumentRecordStores"/> class that also opens connections the host declares (FDW-10425).</summary>
    /// <param name="assignments">Reads the connection each organization is assigned.</param>
    /// <param name="grants">Reads the connections granted to tenants.</param>
    /// <param name="connections">Opens a stored connection as a DocumentRecord connection.</param>
    /// <param name="declared">Opens a connection the host declares as a DocumentRecord connection.</param>
    /// <param name="linkTargetSources">The link target sources the owning packages registered (FDW-8979).</param>
    /// <param name="loggerFactory">Creates the logger of each store.</param>
    /// <param name="logger">The logger.</param>
    public DocumentRecordStores(
        IConnectionAssignmentConfigurationProvider assignments,
        IConnectionGrantConfigurationProvider grants,
        IDocumentRecordConnectionProvider connections,
        IDeclaredDocumentRecordConnectionProvider declared,
        IEnumerable<ILinkTargetSource> linkTargetSources,
        ILoggerFactory? loggerFactory,
        ILogger<DocumentRecordStores>? logger)
        : this(assignments, grants, connections, linkTargetSources, loggerFactory, logger)
    {
        _declared = declared;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDocumentRecordStore>> For(Guid organizationId, CancellationToken cancellationToken = default)
    {
        var assignment = await AssignmentsInForce.For(_assignments, organizationId, Purpose, _logger, cancellationToken).ConfigureAwait(false);
        if (assignment.IsCancelled)
        {
            return assignment.PassUp<IDocumentRecordStore>();
        }

        if (!assignment.HasSucceeded(out var assigned) || assigned is null)
        {
            return assignment.IsNone
                ? Failure.From(DocumentStoreLog<DocumentRecordStores>.NothingAssigned(_logger, organizationId, Purpose))
                : assignment.PassUp<IDocumentRecordStore>();
        }

        // A failed read is passed up with its own code; only a grant that is not there answers GrantMissing (FDW-8952).
        var grant = (await _grants.Get(assigned.GrantId, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(
                DocumentStoreLog<DocumentRecordStores>.GrantMissing(_logger, organizationId, Purpose, assigned.GrantId)));
        if (!grant.HasSucceeded(out var grantValue))
        {
            return grant.PassUp<IDocumentRecordStore>();
        }

        var granted = grantValue!;

        var connection = await Open(granted.ConnectionName, cancellationToken).ConfigureAwait(false);
        if (!connection.HasSucceeded(out var opened) || opened is null)
        {
            return connection.PassUp<IDocumentRecordStore>();
        }

        // Checked again at use, not only when granted: a connection's capabilities are its implementation's, and that can change after the grant.
        if (PurposeLookup.Named(Purpose) is not { } purpose)
        {
            return Failure.From(DocumentStoreLog<DocumentRecordStores>.RecordConnectionUnfit(
                _logger, organizationId, granted.ConnectionName, Purpose, $"the purpose '{Purpose}' is not registered on this host"));
        }

        if (purpose.Unfit(opened) is { } reason)
        {
            return Failure.From(
                DocumentStoreLog<DocumentRecordStores>.RecordConnectionUnfit(_logger, organizationId, granted.ConnectionName, Purpose, reason));
        }

        DocumentStoreLog<DocumentRecordStores>.RecordStoreFound(_logger, organizationId, granted.ConnectionName);
        return Result<IDocumentRecordStore>.Succeeded(new ConnectionDocumentRecordStore(
            opened, organizationId, granted.GranteeTenantId, _linkTargetSources,
            _loggerFactory is null ? NullLogger<ConnectionDocumentRecordStore>.Instance : _loggerFactory.CreateLogger<ConnectionDocumentRecordStore>()));
    }

    // The declared connection of this name, else the stored one. A declared one's refusal is passed up with its own code, and the stored one is not tried.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IDocumentRecordConnection>> Open(string connectionName, CancellationToken cancellationToken)
    {
        if (_declared is not null && _declared.Declares(connectionName))
        {
            var declared = await _declared.Get(connectionName, cancellationToken).ConfigureAwait(false);
            return !declared.HasSucceeded(out var records) || records is not null
                ? declared
                : Failure.From(DocumentStoreLog<DocumentRecordStores>.ConnectionNotOpened(_logger, connectionName, Purpose, declared.CurrentMessage));
        }

        var stored = await _connections.Get(connectionName, cancellationToken).ConfigureAwait(false);
        if (stored.IsCancelled)
        {
            return stored;
        }

        return !stored.HasSucceeded(out var opened) || opened is null
            ? stored.Caused(DocumentStoreLog<DocumentRecordStores>.ConnectionNotOpened(_logger, connectionName, Purpose, stored.CurrentMessage)).PassUp<IDocumentRecordConnection>()
            : stored;
    }
}
