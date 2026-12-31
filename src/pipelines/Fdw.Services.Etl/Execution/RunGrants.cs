using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Extensions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Pipelines.Runs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The stored grants of runs (FDW-6144): the person's own configuration in <c>pipe.RunGrant</c> and <c>pipe.RunGrantPermission</c>, written and retired through the configuration save and retire path and read
/// through the platform's configuration gateway, in the caller's tenant (the row-level security of the tenant filters what is read). The person of a grant is the caller who issues it, read by the rule every
/// run's person is read by (<see cref="RunPerson"/>); no request can state one.
/// </summary>
public sealed class RunGrants : IRunGrants
{
    private const string PathName = "pipe";
    private const string GrantContainerName = "RunGrant";
    private const string PermissionContainerName = "RunGrantPermission";

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly TimeProvider _time;
    private readonly ILogger<RunGrants> _logger;

    /// <summary>Initializes a new instance of the <see cref="RunGrants"/> class.</summary>
    /// <param name="gateways">Gives the platform's configuration gateway.</param>
    /// <param name="authentication">Gives the caller, who is the person of a grant.</param>
    /// <param name="time">The clock a grant's end is judged against.</param>
    /// <param name="logger">The logger.</param>
    public RunGrants(IConfigurationGatewayProvider gateways, IAuthenticationContextAccessor authentication, TimeProvider time, ILogger<RunGrants>? logger = null)
    {
        _gateways = gateways;
        _authentication = authentication;
        _time = time;
        _logger = logger ?? NullLogger<RunGrants>.Instance;
    }

    private static DataStoreTarget GrantTarget => new(PlatformConnection.Name, PathName, GrantContainerName);

    private static DataStoreTarget PermissionTarget => new(PlatformConnection.Name, PathName, PermissionContainerName);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<RunGrant>> Issue(IReadOnlyCollection<string> permissions, DateTimeOffset expiresAt, CancellationToken cancellationToken = default)
    {
        if (RunPerson.Of(_authentication.Current) is not { } person)
        {
            return Failure.From(RunGrantLog<RunGrants>.PersonMissing(_logger));
        }

        var allowed = permissions.Where(permission => !string.IsNullOrWhiteSpace(permission)).Select(permission => permission.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (allowed.Count == 0)
        {
            return Failure.From(RunGrantLog<RunGrants>.PermissionsMissing(_logger, person));
        }

        if (expiresAt <= _time.GetUtcNow())
        {
            return Failure.From(RunGrantLog<RunGrants>.ExpiryNotFuture(_logger, person, expiresAt, _time.GetUtcNow()));
        }

        var row = new RunGrantRecord { PersonId = person, ExpiresAt = expiresAt };

        var written = await Written(row, [.. allowed.Select(permission => new RunGrantPermissionRecord { GrantId = row.Id, Permission = permission })], cancellationToken).ConfigureAwait(false);
        if (written.IsCancelled)
        {
            return written.PassUp<RunGrant>();
        }

        return written.IsFailure
            ? Failure.Combine([Failure.From(RunGrantLog<RunGrants>.NotWritten(_logger, row.Id, written.CurrentMessage)), written])
            : Result<RunGrant>.Succeeded(Of(row, allowed));
    }

    // The grant and all its permissions in one transaction: a write that fails leaves nothing, and the other processes are told of the change once, after the commit. The rows are plain inserts, because
    // the grant is new: it replaces no version of anything.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Written(RunGrantRecord row, IReadOnlyList<RunGrantPermissionRecord> permissions, CancellationToken cancellationToken)
    {
        var begun = await Gateway().BeginTransaction(PlatformConnection.Name, cancellationToken).ConfigureAwait(false);
        if (!begun.HasSucceeded(out var transaction) || transaction is null)
        {
            return begun.PassUp();
        }

        await using (transaction.ConfigureAwait(false))
        {
            var allowed = await transaction.Execute<int>(new InsertCommand<RunGrantPermissionRecord>(permissions), PermissionTarget, cancellationToken).ConfigureAwait(false);
            if (!allowed.HasSucceeded(out _))
            {
                return allowed.PassUp();
            }

            var granted = await transaction.Execute<int>(new InsertCommand<RunGrantRecord>([row]), GrantTarget, cancellationToken).ConfigureAwait(false);
            return granted.HasSucceeded(out _) ? await transaction.Commit(cancellationToken).ConfigureAwait(false) : granted.PassUp();
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<RunGrant>> Read(Guid grantId, CancellationToken cancellationToken = default)
    {
        var rows = await Gateway().Execute<IEnumerable<RunGrantRecord>>(
            Query.From<RunGrantRecord>(PlatformConnection.Name, PathName, GrantContainerName).Where("Id", grantId).Where("IsCurrent", true).Build(), cancellationToken).ConfigureAwait(false);
        if (rows.IsCancelled)
        {
            return rows.PassUp<RunGrant>();
        }

        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
        {
            return Failure.Combine([Failure.From(RunGrantLog<RunGrants>.NotRead(_logger, grantId, rows.CurrentMessage)), rows.PassUp()]);
        }

        if (rowsValue.FirstOrDefault() is not { } row)
        {
            return Failure.From(RunGrantLog<RunGrants>.NotFound(_logger, grantId));
        }

        var permissions = await Gateway().Execute<IEnumerable<RunGrantPermissionRecord>>(
            Query.From<RunGrantPermissionRecord>(PlatformConnection.Name, PathName, PermissionContainerName).Where("GrantId", grantId).Where("IsCurrent", true).Where("IsDeleted", false).Build(), cancellationToken)
            .ConfigureAwait(false);
        if (permissions.IsCancelled)
        {
            return permissions.PassUp<RunGrant>();
        }

        return !permissions.HasSucceeded(out var permissionsValue) || permissionsValue is null
            ? Failure.Combine([Failure.From(RunGrantLog<RunGrants>.NotRead(_logger, grantId, permissions.CurrentMessage)), permissions.PassUp()])
            : Result<RunGrant>.Succeeded(Of(row, [.. permissionsValue.Select(permission => permission.Permission)]));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Revoke(Guid grantId, CancellationToken cancellationToken = default)
    {
        var found = await Read(grantId, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out _))
        {
            return found.PassUp();
        }

        var retired = await Gateway().Execute<ConfigurationWriteResult>(
            new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [grantId], markDeleted: true), GrantTarget, cancellationToken).ConfigureAwait(false);
        if (retired.IsCancelled)
        {
            return retired.WithoutValue();
        }

        return retired.IsFailure ? Failure.Combine([Failure.From(RunGrantLog<RunGrants>.NotWritten(_logger, grantId, retired.CurrentMessage)), retired.PassUp()]) : Result.Succeeded();
    }

    private IDataGateway Gateway()
    {
        var found = _gateways.Get(PlatformConnection.Name);
        return found.HasSucceeded(out var foundValue) && foundValue is { } gateway
            ? gateway
            : throw new InvalidOperationException($"No configuration gateway is available for '{PlatformConnection.Name}'; it must be declared in the host's configurationSchema.json, with the tables {PathName}.{GrantContainerName} and {PathName}.{PermissionContainerName}.", new UnsuccessfulResultException(found.PassUp()));
    }

    private static RunGrant Of(RunGrantRecord row, IReadOnlyList<string> permissions) =>
        new() { Id = row.Id, PersonId = row.PersonId, ExpiresAt = row.ExpiresAt, Permissions = permissions, IsRevoked = row.IsDeleted };
}
