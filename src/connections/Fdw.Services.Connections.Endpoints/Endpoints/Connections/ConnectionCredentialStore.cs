using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.SecretManagers;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.Authentication;
using Fdw.Services.Connections.Endpoints.Logging;
using Fdw.Services.Connections.Results;
using Fdw.Services.SecretManagers.Commands;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Abstractions.Results;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Endpoints;

/// <summary>
/// Stores a connection's credentials for the connection endpoints: the values a caller sends are written to the
/// platform's credential secret manager under secrets the server chooses, and the connection is pointed at them.
/// </summary>
/// <remarks>
/// <para>
/// A credential belongs to one connection, and setting it comes with being allowed to edit that connection; there is
/// no separate permission, and no way to read a credential back (FDW-1086). The caller never names the secret manager
/// or the secret: the secret manager comes from the server setting
/// <see cref="SettingDefinitions.ConnectionCredentialSecretManager"/>, and each secret's name is minted here.
/// </para>
/// <para>
/// One exception, a platform administrator's (FDW-1327): to keep credentials in a secret manager that something else
/// manages, an administrator names the secret manager and each secret on the connection instead of sending values. The
/// platform checks that they can be read, never writes or deletes them (a name it did not mint is left alone), and from
/// then on only a platform administrator may change them: nobody else sends values for the connection or changes what it
/// names. A name in the form the platform mints is never an administrator's to choose.
/// </para>
/// <para>
/// No value is logged or returned. Values are resolved server-side only when the connection is used.
/// </para>
/// </remarks>
public static class ConnectionCredentialStore
{
    // What every stored connection credential is called in the store's own secret-type column. The store requires a type
    // and assumes none (a secret manager that records one refuses a command without it), so the caller states it here.
    private const string StoredSecretType = "ConnectionCredential";

    // Shown when the credential store's failure carried neither a result code nor a coded message: the report says so
    // rather than inventing one.
    private const string StoreResultNotReported = "not reported";

    /// <summary>
    /// Readies a connection's credentials for a save: refuses a request that names where they are stored, then stores
    /// the values it sent (<see cref="Store"/>).
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="connectionType">The connection's type.</param>
    /// <param name="before">The connection's credential slots before the request, or <see langword="null"/> for a new connection.</param>
    /// <param name="connection">The connection's configuration as the request leaves it; its credential references are changed in place.</param>
    /// <param name="credentials">The values the request sent, or <see langword="null"/> when it sent none.</param>
    /// <param name="callerIsPlatformAdmin">Whether the caller is a platform administrator, who alone may name where credentials are kept (FDW-1327).</param>
    /// <param name="services">The request's services.</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was stored and what it replaced, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<ConnectionCredentialWrite>> Prepare<TOwner>(
        IConnectionType connectionType,
        ConnectionCredentialSlots? before,
        IConnectionImplementationConfiguration connection,
        IDictionary<string, string>? credentials,
        bool callerIsPlatformAdmin,
        IServiceProvider services,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        var references = RefuseCallerReferences(connectionType, before, connection, callerIsPlatformAdmin, logger);
        if (!references.IsSuccess)
            return references.PassUp<ConnectionCredentialWrite>();

        var external = await CheckExternal(
            connectionType, before, connection, credentials, callerIsPlatformAdmin, services, logger, cancellationToken).ConfigureAwait(false);
        if (!external.IsSuccess)
            return external.PassUp<ConnectionCredentialWrite>();

        var stored = await Store(connectionType, connection, credentials, services, logger, cancellationToken).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var storedValue))
            return stored.PassUp<ConnectionCredentialWrite>();

        // Secrets the connection named before but names no more (a method that carries fewer credentials, or none) are
        // retired with the ones the new values replace.
        var dropped = Dropped(connectionType, before, connection, logger);
        if (!dropped.HasSucceeded(out var droppedValue))
        {
            // The connection is not saved, so nothing names the secrets just written.
            await Retire(storedValue!.Written, connection.Name, services, logger, cancellationToken).ConfigureAwait(false);
            return dropped.PassUp<ConnectionCredentialWrite>();
        }

        return Result<ConnectionCredentialWrite>.Succeeded(storedValue!.AlsoRetiring(droppedValue!));
    }

    // An administrator may name where credentials are kept, but never in the platform's own minted form: the store deletes
    // minted secrets when a connection stops naming them, and a name in that form could be another connection's. A minted
    // name the connection already had is its own and stays.
    [ReturnsResultCodes(20014)]
    private static Result RefuseMintedName(
        ConnectionCredentialSlots? before, ConnectionCredentialSlots after, string connectionName, ILogger logger)
    {
        var reserved = after.References.Values.FirstOrDefault(
            reference => !string.IsNullOrEmpty(reference) && ConnectionCredentialSecretName.IsMinted(reference!)
                         && before?.References.Values.Contains(reference, StringComparer.Ordinal) != true);
        if (reserved is null)
            return Result.Succeeded();

        return Failure.From(
            ConnectionsResultCodes.ByName("ExternalSecretNameReserved"), logger,
            ResultDetails.Create("name", connectionName, "secret", reserved));
    }

    // True when the connection kept its credentials outside the platform and the request changes where, including clearing.
    private static bool ChangesExternal(ConnectionCredentialSlots? before, ConnectionCredentialSlots after) =>
        before is not null && IsExternal(before) && ReferencesChanged(before, after);

    // What the request does about credentials kept outside the platform (FDW-1327): a caller who is not an administrator may
    // not send values for them; an administrator who names where they are kept sends no values with it, and what is named
    // is checked to be readable before anything is saved.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> CheckExternal<TOwner>(
        IConnectionType connectionType,
        ConnectionCredentialSlots? before,
        IConnectionImplementationConfiguration connection,
        IDictionary<string, string>? credentials,
        bool callerIsPlatformAdmin,
        IServiceProvider services,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken)
    {
        var sentValues = credentials is { Count: > 0 };
        if (sentValues && !callerIsPlatformAdmin && before is not null && IsExternal(before))
        {
            return Failure.From(
                ConnectionsResultCodes.ByName("CredentialsManagedExternally"), logger, ResultDetails.Create("name", connection.Name));
        }

        var named = NamesWhereKept(connectionType, before, connection, logger);
        if (!named.HasSucceeded(out var namedValue))
            return named.PassUp();

        if (!namedValue)
            return Result.Succeeded();

        // An administrator named where the credentials are kept: that is the whole request about them. Values with it would
        // be written to the platform's store under names it mints and the connection pointed away again.
        if (sentValues)
        {
            return Failure.From(
                ConnectionsResultCodes.ByName("CredentialReferenceAndValue"), logger, ResultDetails.Create("name", connection.Name));
        }

        return await VerifyExternal(connectionType, connection, callerIsPlatformAdmin, services, logger, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Refuses a change to where a connection's credentials are stored that came from a caller who may not make it: a
    /// credential field or the secret manager set to a value other than the one the connection already had, or, for a
    /// connection whose credentials are kept externally, any change to them.
    /// </summary>
    /// <param name="connectionType">The connection's type.</param>
    /// <param name="before">The connection's credential slots before the request, or <see langword="null"/> for a new connection.</param>
    /// <param name="after">The connection's configuration as the request would leave it.</param>
    /// <param name="callerIsPlatformAdmin">Whether the caller is a platform administrator (FDW-1327).</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <returns>
    /// Success; <c>CredentialReferenceReserved</c> naming the value a caller who is not a platform administrator tried to
    /// set; <c>CredentialsManagedExternally</c> when such a caller changes credentials kept externally; or
    /// <c>ExternalSecretNameReserved</c> when an administrator names a secret in the form the platform mints.
    /// </returns>
    /// <remarks>
    /// Clearing a reference is allowed (switching to a method that carries no credential) unless the credentials are
    /// kept externally. Naming one is a platform administrator's alone, because whoever can name the secret can make
    /// the connection read any secret the platform holds.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result RefuseCallerReferences(
        IConnectionType connectionType,
        ConnectionCredentialSlots? before,
        IConnectionImplementationConfiguration after,
        bool callerIsPlatformAdmin,
        ILogger logger)
    {
        var slots = connectionType.CredentialSlots(after, logger);
        if (!slots.HasSucceeded(out var slotsValue))
            return slots.PassUp();

        if (!callerIsPlatformAdmin && ChangesExternal(before, slotsValue!))
        {
            return Failure.From(
                ConnectionsResultCodes.ByName("CredentialsManagedExternally"), logger, ResultDetails.Create("name", after.Name));
        }

        var chosen = ChosenByCaller(before, slotsValue!);
        if (chosen is null)
            return Result.Succeeded();

        if (callerIsPlatformAdmin)
            return RefuseMintedName(before, slotsValue!, after.Name, logger);

        return Failure.From(
            ConnectionsResultCodes.ByName("CredentialReferenceReserved"), logger,
            ResultDetails.Create("name", after.Name, "property", chosen));
    }

    /// <summary>
    /// Stores the credential values a request sent and points the connection at them; a request that sends none stores nothing.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="connectionType">The connection's type.</param>
    /// <param name="connection">The connection's configuration; its credential references are changed in place.</param>
    /// <param name="credentials">The values the request sent, keyed by credential field, or <see langword="null"/> when it sent none.</param>
    /// <param name="services">The request's services, for the settings and the secret managers.</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// What was stored and what it replaced, for <see cref="Retire"/> to clean up after the save; or a refusal saying
    /// which fields were wrong, or that no credential secret manager is configured.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<ConnectionCredentialWrite>> Store<TOwner>(
        IConnectionType connectionType,
        IConnectionImplementationConfiguration connection,
        IDictionary<string, string>? credentials,
        IServiceProvider services,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        var slots = connectionType.CredentialSlots(connection, logger);
        if (!slots.HasSucceeded(out var slotsValue))
            return slots.PassUp<ConnectionCredentialWrite>();

        var existing = slotsValue!;
        if (credentials is null || credentials.Count == 0)
            return Result<ConnectionCredentialWrite>.Succeeded(ConnectionCredentialWrite.Nothing);

        var supplied = CheckFields(connection, existing, credentials, logger);
        if (!supplied.HasSucceeded(out var suppliedValue))
            return supplied.PassUp<ConnectionCredentialWrite>();

        var manager = await CredentialManager(services, logger, cancellationToken).ConfigureAwait(false);
        if (!manager.HasSucceeded(out var managerValue))
            return manager.PassUp<ConnectionCredentialWrite>();

        var (managerName, secretManager) = managerValue;
        var written = await Write(secretManager, suppliedValue!, logger, connection.Name, cancellationToken).ConfigureAwait(false);
        if (!written.HasSucceeded(out var writtenValue))
            return written.PassUp<ConnectionCredentialWrite>();

        var keys = writtenValue!;
        var bound = connectionType.BindCredentials(connection, managerName, keys, logger);
        if (!bound.IsSuccess)
        {
            await Delete(secretManager, keys.Values, connection.Name, logger, cancellationToken).ConfigureAwait(false);
            return bound.PassUp<ConnectionCredentialWrite>();
        }

        ConnectionEndpointLog<TOwner>.CredentialsStored(logger, connection.Name, keys.Count);
        return Result<ConnectionCredentialWrite>.Succeeded(new ConnectionCredentialWrite(
            keys.Values.Select(key => new StoredSecret(managerName, key)).ToList(),
            Named(existing, keys.Keys)));
    }

    /// <summary>
    /// Deletes secrets a connection no longer names: the ones a save replaced, or, when the save failed, the ones just written.
    /// Only secrets the store minted are deleted (<see cref="ConnectionCredentialSecretName.IsMinted"/>); any other name is a
    /// secret someone else keeps, and it is logged and left (FDW-1206).
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="secrets">The secrets to delete.</param>
    /// <param name="connectionName">The connection they belonged to, for the log.</param>
    /// <param name="services">The request's services, for the secret managers.</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when every secret has been asked to be deleted.</returns>
    /// <remarks>
    /// A secret that cannot be deleted is logged and left: the connection no longer names it, so it is never read again,
    /// and failing the request after the connection was saved would report a save that happened as one that did not.
    /// </remarks>
    public static async Task Retire<TOwner>(
        IReadOnlyList<StoredSecret> secrets,
        string connectionName,
        IServiceProvider services,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        if (secrets.Count == 0)
            return;

        var provider = services.GetRequiredService<ISecretManagerProvider>();
        foreach (var group in MintedOnly(secrets, connectionName, logger).GroupBy(secret => secret.SecretManagerName, StringComparer.Ordinal))
        {
            var manager = await provider.Resolve(services.GetRequiredService<IAuthenticationContextAccessor>(), group.Key, cancellationToken).ConfigureAwait(false);
            if (!manager.HasSucceeded(out var managerValue) || managerValue is null)
            {
                // The save or the delete is already answered, so what stays behind is logged for an operator.
                manager.PassUp().LogAndEnd(reason => ConnectionEndpointLog<TOwner>.CredentialSecretManagerUnavailable(logger, connectionName, group.Key, reason.Message));
                continue;
            }

            await Delete(managerValue, group.Select(secret => secret.SecretKey), connectionName, logger, cancellationToken).ConfigureAwait(false);
        }
    }

    // The secrets the store may delete: the ones it minted. A name the store did not mint is a secret someone else keeps and
    // the connection only points at; it is logged and left, here at the one place every secret delete passes through.
    private static List<StoredSecret> MintedOnly<TOwner>(IReadOnlyList<StoredSecret> secrets, string connectionName, ILogger<TOwner> logger)
    {
        var minted = new List<StoredSecret>(secrets.Count);
        foreach (var secret in secrets)
        {
            if (ConnectionCredentialSecretName.IsMinted(secret.SecretKey))
                minted.Add(secret);
            else
                ConnectionEndpointLog<TOwner>.CredentialLeftAlone(logger, connectionName, secret.SecretManagerName, secret.SecretKey);
        }

        return minted;
    }

    /// <summary>
    /// The secrets a connection's credential slots name, under the secret manager they name. Deleting them is
    /// <see cref="Retire"/>'s decision: it deletes only the ones the store minted.
    /// </summary>
    /// <param name="connectionType">The connection's type.</param>
    /// <param name="connection">The connection as stored.</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <returns>The secrets, none when the connection names none; or the refusal when its credentials cannot be determined.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<IReadOnlyList<StoredSecret>> Owned(IConnectionType connectionType, IConnectionImplementationConfiguration connection, ILogger logger)
    {
        var slots = connectionType.CredentialSlots(connection, logger);
        if (!slots.HasSucceeded(out var slotsValue))
            return slots.PassUp<IReadOnlyList<StoredSecret>>();

        return Result<IReadOnlyList<StoredSecret>>.Succeeded(Named(slotsValue!, slotsValue!.Fields));
    }

    /// <summary>
    /// Deletes a connection together with the secrets it owns: the secrets are read first, the connection is deleted, and
    /// the secrets are deleted only once the connection is gone (FDW-1202).
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="connectionType">The connection's type.</param>
    /// <param name="connection">The connection as stored, read before the delete.</param>
    /// <param name="deleteConnection">Deletes the connection itself.</param>
    /// <param name="services">The request's services, for the secret managers.</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The connection delete's result; a connection whose credentials cannot be determined is refused and not deleted.</returns>
    /// <remarks>
    /// Why the secrets go second: a connection that failed to delete still names them, and deleting them first would leave
    /// a live connection pointing at nothing. A secret that cannot be deleted is logged by <see cref="Retire"/> and left;
    /// the connection is gone, so nothing reads it again, and failing a delete that happened would report it as one that did not.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    [ReturnsCodesOfArgument(nameof(deleteConnection))]
    public static async Task<Result> DeleteConnection<TOwner>(
        IConnectionType connectionType,
        IConnectionImplementationConfiguration connection,
        Func<CancellationToken, Task<Result>> deleteConnection,
        IServiceProvider services,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        var owned = Owned(connectionType, connection, logger);
        if (!owned.HasSucceeded(out var ownedValue))
            return owned.PassUp();

        var deleted = await deleteConnection(cancellationToken).ConfigureAwait(false);
        if (deleted.IsSuccess)
            await Retire(ownedValue!, connection.Name, services, logger, cancellationToken).ConfigureAwait(false);

        return deleted;
    }

    /// <summary>
    /// Tells whether a connection's credentials are kept outside the platform's credential store: it names a secret
    /// manager and at least one set secret whose name the store did not mint (FDW-1327).
    /// </summary>
    /// <param name="slots">The connection's credential slots.</param>
    /// <returns><see langword="true"/> when an administrator named where a credential is kept.</returns>
    /// <remarks>The rule is <see cref="ConnectionCredentialSecretName.IsExternal(ConnectionCredentialSlots)"/>, which the connection provider asks at use.</remarks>
    public static bool IsExternal(ConnectionCredentialSlots slots) => ConnectionCredentialSecretName.IsExternal(slots);

    /// <summary>Tells whether one credential field of a connection is kept outside the platform's credential store.</summary>
    /// <param name="slots">The connection's credential slots.</param>
    /// <param name="field">The credential field.</param>
    /// <returns><see langword="true"/> when the field names a secret the store did not mint.</returns>
    public static bool IsExternal(ConnectionCredentialSlots slots, string field) => ConnectionCredentialSecretName.IsExternal(slots, field);

    /// <summary>
    /// Says which platform administrator stated the connection's external credential reference, for the stamp the row is saved with (FDW-9302).
    /// </summary>
    /// <param name="owner">The connection's name, for the message.</param>
    /// <param name="before">The connection's credential slots before the request, or <see langword="null"/> for a new connection.</param>
    /// <param name="beforeStatedBy">The stamp the stored connection carries, or <see langword="null"/> when it carries none.</param>
    /// <param name="after">The connection's credential slots as the request would leave them.</param>
    /// <param name="statedByRequest">Whether the request itself states the manager or a credential field (an update that names them again, even unchanged).</param>
    /// <param name="callerIsPlatformAdmin">Whether the caller is a platform administrator.</param>
    /// <param name="callerId">The caller's user id.</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <returns>
    /// The administrator's id when one states or changes an external reference, or states an unstamped one again; the stored stamp when the request leaves the reference
    /// as it was; none when the connection names no external reference. A caller who is not an administrator and changes one is refused (<c>CredentialReferenceReserved</c>);
    /// an administrator the context cannot name is refused (<c>SecretReferenceCallerUnknown</c>).
    /// </returns>
    /// <remarks>
    /// A stamp is written only here, from the administrator's own request: a stamp a request body carries is replaced by what this answers. When it was stated is the version
    /// the row is written as (its modify date); the row keeps who.
    /// </remarks>
    [ReturnsResultCodes(20003, 20005)]
    public static Result<Guid?> Attest(
        string owner,
        ConnectionCredentialSlots? before,
        Guid? beforeStatedBy,
        ConnectionCredentialSlots after,
        bool statedByRequest,
        bool callerIsPlatformAdmin,
        Guid? callerId,
        ILogger logger)
    {
        if (!ConnectionCredentialSecretName.IsExternal(after))
            return Result<Guid?>.NoValue();

        var changed = ExternalChosenByCaller(before, after);
        if (changed is not null && !callerIsPlatformAdmin)
        {
            return Failure.From(
                ConnectionsResultCodes.ByName("CredentialReferenceReserved"), logger, ResultDetails.Create("name", owner, "property", changed));
        }

        if (!callerIsPlatformAdmin || (changed is null && !statedByRequest))
            return beforeStatedBy is { } statedBefore ? Result<Guid?>.Succeeded(statedBefore) : Result<Guid?>.NoValue();

        return callerId is { } id && id != Guid.Empty
            ? Result<Guid?>.Succeeded(id)
            : Failure.From(
                SecretManagerResultCodes.ByName("SecretReferenceCallerUnknown"), logger, ResultDetails.Create("owner", owner));
    }

    /// <summary>Stamps the connection with the administrator who stated its external credential reference (<see cref="Attest"/>), replacing whatever stamp the request body carried.</summary>
    /// <param name="owner">The connection's name, for the message.</param>
    /// <param name="connectionType">The connection's type.</param>
    /// <param name="before">The connection's credential slots before the request, or <see langword="null"/> for a new connection.</param>
    /// <param name="beforeStatedBy">The stamp the stored connection carries, or <see langword="null"/> when it carries none.</param>
    /// <param name="connection">The connection as the request would leave it, after its credentials were prepared.</param>
    /// <param name="statedByRequest">Whether the request itself states the manager or a credential field.</param>
    /// <param name="callerIsPlatformAdmin">Whether the caller is a platform administrator.</param>
    /// <param name="callerId">The caller's user id.</param>
    /// <param name="logger">The calling endpoint's logger.</param>
    /// <returns>Success, with the stamp set on the connection; otherwise the refusal, and the connection is not to be saved.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result Stamp(
        string owner,
        IConnectionType connectionType,
        ConnectionCredentialSlots? before,
        Guid? beforeStatedBy,
        IConnectionImplementationConfiguration connection,
        bool statedByRequest,
        bool callerIsPlatformAdmin,
        Guid? callerId,
        ILogger logger)
    {
        var after = connectionType.CredentialSlots(connection, logger);
        if (!after.HasSucceeded(out var afterValue))
            return after.PassUp();

        var stated = Attest(owner, before, beforeStatedBy, afterValue!, statedByRequest, callerIsPlatformAdmin, callerId, logger);
        if (!stated.HasSucceeded(out var statedValue))
            return stated.PassUp();

        connection.SecretReferenceStatedBy = statedValue;
        return Result.Succeeded();
    }

    // The first external credential reference the request set to a value of its own: an external field, or the secret manager when one is external.
    private static string? ExternalChosenByCaller(ConnectionCredentialSlots? before, ConnectionCredentialSlots after)
    {
        foreach (var field in after.Fields.Where(field => ConnectionCredentialSecretName.IsExternal(after, field)))
        {
            string? was = null;
            before?.References.TryGetValue(field, out was);
            if (SecretReferenceReservation.IsChosen(was, after.References[field]))
                return field;
        }

        return SecretReferenceReservation.IsChosen(before?.SecretManagerName, after.SecretManagerName)
            ? ConnectionCredentialProperties.SecretManager
            : null;
    }

    // True when the request names a secret manager or a secret the connection did not name before: the connection is to
    // keep its credentials where someone else keeps them. Only an administrator gets this far (RefuseCallerReferences).
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<bool> NamesWhereKept(
        IConnectionType connectionType, ConnectionCredentialSlots? before, IConnectionImplementationConfiguration connection, ILogger logger)
    {
        var slots = connectionType.CredentialSlots(connection, logger);
        if (!slots.HasSucceeded(out var slotsValue))
            return slots.PassUp<bool>();

        return Result<bool>.Succeeded(ChosenByCaller(before, slotsValue!) is not null);
    }

    // Any difference in where a connection's credentials are kept, including a cleared reference.
    private static bool ReferencesChanged(ConnectionCredentialSlots before, ConnectionCredentialSlots after)
    {
        if (!string.Equals(before.SecretManagerName, after.SecretManagerName, StringComparison.Ordinal))
            return true;

        foreach (var field in after.Fields.Union(before.Fields, StringComparer.OrdinalIgnoreCase))
        {
            before.References.TryGetValue(field, out var was);
            after.References.TryGetValue(field, out var now);
            if (!string.Equals(was ?? string.Empty, now ?? string.Empty, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    // Checks what an administrator named: the secret manager is registered and each named secret can be read. The value is
    // read to prove the secret is there and is dropped at once; nothing logs, keeps or returns it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> VerifyExternal<TOwner>(
        IConnectionType connectionType,
        IConnectionImplementationConfiguration connection,
        bool callerIsPlatformAdmin,
        IServiceProvider services,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken)
    {
        var slots = connectionType.CredentialSlots(connection, logger);
        if (!slots.HasSucceeded(out var slotsValue))
            return slots.PassUp();

        // Naming where credentials are kept names the secret manager and every credential the connection needs.
        if (slotsValue!.MissingRequiredFields.Count > 0)
        {
            return Failure.From(
                ConnectionsResultCodes.ByName("CredentialRequired"), logger,
                ResultDetails.Create(
                    "name", connection.Name,
                    "method", slotsValue.Method,
                    "missing", string.Join(", ", slotsValue.MissingRequiredFields)));
        }

        var managerName = slotsValue.SecretManagerName;
        if (managerName is null)
            return Result.Succeeded();

        var accessor = services.GetRequiredService<IAuthenticationContextAccessor>();
        var platforms = callerIsPlatformAdmin
            ? await PlatformsManager(managerName, accessor, services, cancellationToken).ConfigureAwait(false)
            : Result<ISecretManager>.NoValue();
        // A manager that is not the platform's is looked up in the caller's own session: one the caller's tenant does not reach is refused here, at save (FDW-9246).
        var opened = platforms.IsNone
            ? await services.GetRequiredService<ISecretManagerProvider>().Get(managerName, cancellationToken).ConfigureAwait(false)
            : platforms;
        if (opened.IsCancelled)
            return opened.WithoutValue();

        var fields = string.Join(", ", slotsValue.Fields);
        var unavailable = ResultDetails.Create("name", connection.Name, "secretManager", managerName, "field", fields)
            .With("reason", "the secret manager is not registered");
        // 2.0 (FDW-6064, FDW-7030): the failure the provider answered is passed up whole with Caused, keeping its code, and the refusal is the last message.
        if (!opened.HasSucceeded(out var openedValue))
        {
            return opened.Caused(ConnectionEndpointLog<TOwner>.ExternalCredentialUnavailable(logger, connection.Name, fields, managerName, "secret manager not registered")).WithoutValue().WithDetails(unavailable);
        }

        if (openedValue is null)
            return Failure.From(ConnectionsResultCodes.ByName("ExternalCredentialUnavailable"), logger, unavailable);

        foreach (var field in slotsValue.SetFields)
        {
            var read = await ReadNamed(openedValue, !platforms.IsNone, slotsValue.References[field]!, accessor, cancellationToken).ConfigureAwait(false);
            if (read.IsSuccess)
                continue;

            if (read.IsCancelled)
                return read.WithoutValue();

            var reason = StoreResultCode(read.WithoutValue());
            return read.Caused(ConnectionEndpointLog<TOwner>.ExternalCredentialUnavailable(logger, connection.Name, field, managerName, reason)).WithoutValue().WithDetails(ResultDetails.Create("name", connection.Name, "secretManager", managerName, "field", field).With("reason", reason));
        }

        return Result.Succeeded();
    }

    // The platform's own secret manager of a name a platform administrator names, or none. The platform's managers belong to the system tenant, which no person's
    // session reads, so the row is looked for in the platform's scope, by its owner: another tenant's manager of that name is never taken for it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<ISecretManager>> PlatformsManager(
        string name, IAuthenticationContextAccessor accessor, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (services.GetService<ISecretManagerConfigurationProvider>() is not IPlatformOwnedReader<ISecretManagerImplementationConfiguration> platformOwned)
            return Result<ISecretManager>.NoValue();

        using var platform = new SystemAuthenticationContextScope(accessor);
        var own = await platformOwned.GetPlatformOwned(name, cancellationToken).ConfigureAwait(false);
        return own.HasSucceeded(out var manager) && manager is not null
            ? await services.GetRequiredService<ISecretManagerProvider>().Get(manager.Id, cancellationToken).ConfigureAwait(false)
            : own.PassUp<ISecretManager>();
    }

    // Reads a named secret where the connection will read it when it is opened: the platform's own manager in the platform's scope, any other in the caller's session.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static Task<Result<SecretValue>> ReadNamed(
        ISecretManager manager, bool isPlatforms, string key, IAuthenticationContextAccessor accessor, CancellationToken cancellationToken)
    {
        var command = GetSecretManagerCommand.Latest(container: null, secretKey: key);
        return isPlatforms
            ? manager.ExecuteInPlatformScope(accessor, command, cancellationToken)
            : manager.Execute(command, cancellationToken);
    }

    // The first credential reference the caller set to a value of its own: a field or the secret manager that now names
    // something the connection did not name before. A cleared value is not a choice. The comparison is the one every route that
    // takes a secret reference uses (SecretReferenceReservation.IsChosen, FDW-9223).
    private static string? ChosenByCaller(ConnectionCredentialSlots? before, ConnectionCredentialSlots after)
    {
        foreach (var field in after.Fields)
        {
            after.References.TryGetValue(field, out var now);
            string? was = null;
            before?.References.TryGetValue(field, out was);
            if (SecretReferenceReservation.IsChosen(was, now))
                return field;
        }

        return SecretReferenceReservation.IsChosen(before?.SecretManagerName, after.SecretManagerName)
            ? ConnectionCredentialProperties.SecretManager
            : null;
    }

    // The values sent must name exactly the credentials the method uses, each with a value. The field names are
    // returned as the method spells them.
    [ReturnsResultCodes(20006)]
    private static Result<IReadOnlyDictionary<string, string>> CheckFields(
        IConnectionImplementationConfiguration connection,
        ConnectionCredentialSlots existing,
        IDictionary<string, string> credentials,
        ILogger logger)
    {
        var byField = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in existing.Fields)
        {
            var sent = credentials.FirstOrDefault(entry => string.Equals(entry.Key, field, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(sent.Value))
                byField[field] = sent.Value;
        }

        var unknown = credentials.Keys.Any(key => !existing.Fields.Contains(key, StringComparer.OrdinalIgnoreCase));
        if (!unknown && byField.Count == existing.Fields.Count && existing.Fields.Count > 0)
            return Result<IReadOnlyDictionary<string, string>>.Succeeded(byField);

        return Failure.From(
            ConnectionsResultCodes.ByName("CredentialFieldsInvalid"),
            logger,
            ResultDetails.Create(
                "name", connection.Name,
                "method", existing.Method,
                "expected", string.Join(", ", existing.Fields))
                .With("supplied", string.Join(", ", credentials.Where(entry => !string.IsNullOrEmpty(entry.Value)).Select(entry => entry.Key))));
    }

    // The secret manager the server setting names. Nothing guesses one when the setting is empty.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<(string Name, ISecretManager Manager)>> CredentialManager(
        IServiceProvider services, ILogger logger, CancellationToken cancellationToken)
    {
        // Both are platform services every host registers; a host that lacks one is a wiring defect, and resolving
        // them as required makes it fail loudly instead of reading as "not configured".
        var settings = services.GetRequiredService<IEffectiveSettingsProvider>();
        var secrets = services.GetRequiredService<ISecretManagerProvider>();

        var stated = await settings.Read<string>(SettingDefinitions.ConnectionCredentialSecretManager, null, null, cancellationToken).ConfigureAwait(false);
        if (!stated.HasSucceeded(out var statedValue) || statedValue is not { } read)
            return stated.PassUp<(string, ISecretManager)>();

        if (!read.TryGetValue(out var name) || string.IsNullOrWhiteSpace(name))
        {
            return Failure.From(
                ConnectionsResultCodes.ByName("CredentialStoreNotConfigured"), logger,
                ResultDetails.Create("setting", SettingDefinitions.ConnectionCredentialSecretManager));
        }

        var manager = await secrets.Resolve(services.GetRequiredService<IAuthenticationContextAccessor>(), name, cancellationToken).ConfigureAwait(false);
        if (!manager.HasSucceeded(out var managerValue))
            return manager.PassUp<(string, ISecretManager)>();

        return managerValue is { } opened
            ? Result<(string, ISecretManager)>.Succeeded((name, opened))
            : Failure.From(
                ConnectionsResultCodes.ByName("CredentialStoreNotConfigured"), logger,
                ResultDetails.Create("setting", SettingDefinitions.ConnectionCredentialSecretManager));
    }

    // Writes each value under a fresh secret name and returns the name per field. A failure deletes what was written.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IReadOnlyDictionary<string, string>>> Write<TOwner>(
        ISecretManager secretManager,
        IReadOnlyDictionary<string, string> valueByField,
        ILogger<TOwner> logger,
        string connectionName,
        CancellationToken cancellationToken)
    {
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var credential in valueByField)
        {
            var minted = ConnectionCredentialSecretName.Mint(connectionName, credential.Key, logger);
            if (!minted.HasSucceeded(out var mintedValue))
            {
                await Delete(secretManager, keys.Values, connectionName, logger, cancellationToken).ConfigureAwait(false);
                return minted.PassUp<IReadOnlyDictionary<string, string>>();
            }

            var key = mintedValue!;
            var set = await secretManager
                .Execute(
                    SetSecretManagerCommand.WithSecretType(container: null, secretKey: key, secretValue: credential.Value, secretType: StoredSecretType),
                    cancellationToken)
                .ConfigureAwait(false);
            if (set.IsCancelled)
            {
                // The caller cancelled, so its token is spent: the secrets already written are removed without it, or they would be left behind.
                await Delete(secretManager, keys.Values, connectionName, logger, CancellationToken.None).ConfigureAwait(false);
                return set.PassUp<IReadOnlyDictionary<string, string>>();
            }

            if (!set.IsSuccess)
            {
                await Delete(secretManager, keys.Values, connectionName, logger, cancellationToken).ConfigureAwait(false);

                // The store's own failure is its business (a validation code of its own would read to the caller as a bad
                // request when the request was fine): the caller learns which credential could not be stored and the
                // store's result code; the store's message stays in the log.
                var reason = StoreResultCode(set.PassUp());
                return Failure.From(
                    ConnectionsResultCodes.ByName("CredentialPersistFailed"), logger,
                    ResultDetails.Create("name", connectionName, "field", credential.Key, "reason", reason));
            }

            keys[credential.Key] = key;
        }

        return Result<IReadOnlyDictionary<string, string>>.Succeeded(keys);
    }

    // The result code the credential store reported for a failed write: the code on the result when it returned one,
    // else the code of the message it logged.
    private static string StoreResultCode(Result failure)
    {
        if (failure.RootCause is not { } cause)
            return StoreResultNotReported;

        if (cause.Code is { } code)
            return code.Code;

        var messageCode = cause.Messages.Select(message => message.Code).FirstOrDefault(candidate => !string.IsNullOrEmpty(candidate));
        return messageCode is null ? StoreResultNotReported : messageCode;
    }

    private static async Task Delete<TOwner>(
        ISecretManager secretManager,
        IEnumerable<string> secretKeys,
        string connectionName,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken)
    {
        foreach (var key in secretKeys)
        {
            var deleted = await secretManager
                .Execute(DeleteSecretManagerCommand.PermanentlyDelete(container: null, secretKey: key), cancellationToken)
                .ConfigureAwait(false);
            // The save or the delete is already answered, so a secret that stays behind is logged for an operator.
            deleted.LogAndEnd(reason => ConnectionEndpointLog<TOwner>.CredentialRetireFailed(logger, connectionName, key, reason.Message));
        }
    }

    // The secrets the slots name for the given fields: the ones new values replace.
    private static List<StoredSecret> Named(ConnectionCredentialSlots slots, IEnumerable<string> fields)
    {
        if (slots.SecretManagerName is not { } manager)
            return [];

        return fields
            .Select(field => slots.References.TryGetValue(field, out var reference) ? reference : null)
            .Where(reference => !string.IsNullOrEmpty(reference))
            .Select(reference => new StoredSecret(manager, reference!))
            .ToList();
    }

    // The secrets the connection named before the request and names no more after it. When what it names now cannot be read, no secret is known to be
    // unused, so the failure passes up and nothing is deleted.
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<List<StoredSecret>> Dropped(
        IConnectionType connectionType, ConnectionCredentialSlots? before, IConnectionImplementationConfiguration after, ILogger logger)
    {
        if (before is null)
            return Result<List<StoredSecret>>.Succeeded([]);

        var now = connectionType.CredentialSlots(after, logger);
        if (!now.HasSucceeded(out var nowValue))
            return now.PassUp<List<StoredSecret>>();

        var named = nowValue!.References.Values.Where(reference => !string.IsNullOrEmpty(reference)).Select(reference => reference!).ToList();
        var gone = before.Fields.Where(field =>
            before.References.TryGetValue(field, out var reference)
            && !string.IsNullOrEmpty(reference)
            && !named.Contains(reference!, StringComparer.Ordinal));
        return Result<List<StoredSecret>>.Succeeded(Named(before, gone));
    }
}
