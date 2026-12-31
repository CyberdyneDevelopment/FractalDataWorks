using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Connections.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections;

/// <summary>
/// Finds the document storage an organization uses for a purpose and narrows it to the organization's folder (FDW-1581).
/// </summary>
/// <remarks>
/// The assignment names a grant; the grant names a connection and a folder; the store is the connection narrowed to the grant's folder
/// plus the assignment's base folder. Every step that finds nothing is a clear refusal: there is no default connection, no default
/// folder and no other organization's store to fall back to. New files go to the assignment in force; a file already written is read
/// through the assignment it was stored under, in force or superseded (FDW-3396).
/// </remarks>
public sealed class DocumentStores : IDocumentStores
{
    private readonly IConnectionAssignmentConfigurationProvider _assignments;
    private readonly IConnectionGrantConfigurationProvider _grants;
    private readonly IDocumentConnectionProvider _connections;
    private readonly ILoggerFactory? _loggerFactory;
    private readonly ILogger<DocumentStores> _logger;

    /// <summary>Initializes a new instance of the <see cref="DocumentStores"/> class.</summary>
    /// <param name="assignments">Reads the connection each organization is assigned.</param>
    /// <param name="grants">Reads the connections granted to tenants.</param>
    /// <param name="connections">Opens the granted connection.</param>
    /// <param name="loggerFactory">Creates the logger of each store.</param>
    /// <param name="logger">The logger.</param>
    public DocumentStores(
        IConnectionAssignmentConfigurationProvider assignments,
        IConnectionGrantConfigurationProvider grants,
        IDocumentConnectionProvider connections,
        ILoggerFactory? loggerFactory,
        ILogger<DocumentStores>? logger)
    {
        _assignments = assignments;
        _grants = grants;
        _connections = connections;
        _loggerFactory = loggerFactory;
        _logger = logger ?? NullLogger<DocumentStores>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDocumentStore>> For(Guid organizationId, string purpose, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(purpose))
        {
            return Failure.From(DocumentStoreLog<DocumentStores>.PurposeRequired(_logger, organizationId));
        }

        var assignment = await AssignmentsInForce.For(_assignments, organizationId, purpose, _logger, cancellationToken).ConfigureAwait(false);
        if (!assignment.HasSucceeded(out var assignmentValue) || assignmentValue is null)
        {
            return !assignment.IsNone
                ? assignment.PassUp<IDocumentStore>()
                : Failure.From(DocumentStoreLog<DocumentStores>.NothingAssigned(_logger, organizationId, purpose));
        }

        var store = await Open(organizationId, assignmentValue, cancellationToken).ConfigureAwait(false);
        if (!store.HasSucceeded(out var storeValue) || storeValue is not { } opened)
        {
            return store.PassUp<IDocumentStore>();
        }

        DocumentStoreLog<DocumentStores>.StoreFound(_logger, organizationId, opened.ConnectionName, purpose, opened.Root);
        return Result<IDocumentStore>.Succeeded(opened.Store);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDocumentStore>> Stored(Guid organizationId, Guid storedUnder, CancellationToken cancellationToken = default)
    {
        // A failed read is passed up with its own code; only an assignment that is not there, or is deleted, answers StoredUnderNotFound (FDW-8952).
        var read = (await _assignments.Get(storedUnder, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => StoredUnderNotFound(organizationId, storedUnder));
        if (!read.HasSucceeded(out var assignment) || assignment is null)
        {
            return read.PassUp<IDocumentStore>();
        }

        if (assignment.IsDeleted)
        {
            return StoredUnderNotFound(organizationId, storedUnder);
        }

        if (assignment.OrganizationId != organizationId)
        {
            return Failure.From(DocumentStoreLog<DocumentStores>.StoredUnderOtherOrganization(_logger, organizationId, storedUnder, assignment.OrganizationId));
        }

        var store = await Open(organizationId, assignment, cancellationToken).ConfigureAwait(false);
        if (!store.HasSucceeded(out var storeValue) || storeValue is not { } opened)
        {
            return store.PassUp<IDocumentStore>();
        }

        DocumentStoreLog<DocumentStores>.StoredUnderFound(_logger, organizationId, storedUnder, opened.ConnectionName, assignment.Purpose, opened.Root);
        return Result<IDocumentStore>.Succeeded(opened.Store);
    }

    [ReturnsResultCodes(32802)]
    private Failure StoredUnderNotFound(Guid organizationId, Guid storedUnder) =>
        Failure.From(DocumentStoreLog<DocumentStores>.StoredUnderNotFound(_logger, organizationId, storedUnder));

    // The store an assignment leads to: its grant's connection, narrowed to the grant's folder plus the assignment's base folder, and
    // named by the assignment so a file written through it can be read through it again.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<OpenedStore>> Open(
        Guid organizationId, IConnectionAssignmentImplementationConfiguration assignment, CancellationToken cancellationToken)
    {
        // A failed read is passed up with its own code; only a grant that is not there answers GrantMissing (FDW-8952).
        var read = (await _grants.Get(assignment.GrantId, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(DocumentStoreLog<DocumentStores>.GrantMissing(_logger, organizationId, assignment.Purpose, assignment.GrantId)));
        if (!read.HasSucceeded(out var grant) || grant is null)
        {
            return read.PassUp<OpenedStore>();
        }

        var folder = Folder(organizationId, grant, assignment);
        if (!folder.HasSucceeded(out var folderValue))
        {
            return folder.PassUp<OpenedStore>();
        }

        var connection = await _connections.Get(grant.ConnectionName, cancellationToken).ConfigureAwait(false);
        if (!connection.HasSucceeded(out var connectionValue))
        {
            return connection.Caused(DocumentStoreLog<DocumentStores>.ConnectionNotOpened(_logger, grant.ConnectionName, assignment.Purpose, connection.CurrentMessage)).PassUp<OpenedStore>();
        }

        if (connectionValue is null)
        {
            return Failure.From(DocumentStoreLog<DocumentStores>.ConnectionNotOpened(_logger, grant.ConnectionName, assignment.Purpose, connection.CurrentMessage));
        }

        return Result<OpenedStore>.Succeeded(new OpenedStore(
            new NarrowedDocumentStore(connectionValue, folderValue, assignment.Id, _loggerFactory?.CreateLogger<NarrowedDocumentStore>()),
            grant.ConnectionName,
            folderValue.Value));
    }

    // The grant's folder with the assignment's base folder inside it. Both are parsed as document paths, so a separator or a parent
    // segment that does not belong is refused here, and a missing folder is the root, which is a stated state: the whole connection
    // for a grant with no folder, the whole grant for an assignment with no base.
    [ReturnsResultCodes(22801, 20451, 91010)]
    private Result<DocumentPath> Folder(Guid organizationId, IConnectionGrantImplementationConfiguration grant, IConnectionAssignmentImplementationConfiguration assignment)
    {
        var grantFolder = DocumentPath.Parse(grant.FolderPath, _logger);
        if (!grantFolder.HasSucceeded(out var grantFolderValue))
        {
            return grantFolder.Caused(DocumentStoreLog<DocumentStores>.FolderInvalid(_logger, "grant", grant.FolderPath, organizationId, grantFolder.CurrentMessage)).WithoutValue().PassUp<DocumentPath>();
        }

        var baseFolder = DocumentPath.Parse(assignment.BaseFolder, _logger);
        return !baseFolder.HasSucceeded(out var baseFolderValue)
            ? baseFolder.Caused(DocumentStoreLog<DocumentStores>.FolderInvalid(_logger, "base", assignment.BaseFolder, organizationId, baseFolder.CurrentMessage)).WithoutValue().PassUp<DocumentPath>()
            : Result<DocumentPath>.Succeeded(grantFolderValue.Combine(baseFolderValue));
    }
}
