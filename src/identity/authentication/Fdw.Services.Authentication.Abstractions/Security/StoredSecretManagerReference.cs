using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.SecretManagers.Abstractions;

namespace Fdw.Services.Authentication.Abstractions.Security;

/// <summary>
/// Resolves a secret manager that a stored reference names, in the platform's scope (FDW-9246).
/// </summary>
/// <remarks>
/// <para>
/// A stored reference is a secret manager name the platform stated and keeps: a connection's credential reference, a setting, a host's configuration row. The managers the platform seeds belong
/// to the system tenant, which only the system context reads, so resolving one for a caller's request is the platform's own act and reads in the platform's scope.
/// </para>
/// <para>
/// Only the lookup of the manager (<c>Resolve</c>) and the read of the secret the platform stated (<c>ExecuteInPlatformScope</c>) run in that scope: each ends before it returns,
/// so the value and everything else the caller does run in the caller's own session. Never pass a name that a caller of the request stated: the provider's Get by name (<see cref="ISecretManagerProvider"/>) in the caller's own session is the call for that, and it
/// answers what a missing manager answers for a manager the caller's tenant does not reach. The one exception is the check of a connection a platform administrator saves: only such a
/// caller may name the platform's manager, and the check then reads the secret as the connection will when it is opened.
/// </para>
/// </remarks>
public static class StoredSecretManagerReference
{
    /// <summary>Resolves the manager a stored reference names, in the platform's scope.</summary>
    /// <param name="provider">The secret manager provider.</param>
    /// <param name="accessor">The ambient accessor the platform's scope is set on for the lookup and restored after.</param>
    /// <param name="name">The secret manager's name, as stored.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The manager, or the provider's failure for the name.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<ISecretManager>> Resolve(
        this ISecretManagerProvider provider,
        IAuthenticationContextAccessor accessor,
        string name,
        CancellationToken cancellationToken = default)
    {
        using var platform = new SystemAuthenticationContextScope(accessor);
        return await provider.Get(name, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs a command on a manager a stored reference resolved, in the platform's scope: the read of a secret the platform stated.</summary>
    /// <param name="manager">The manager <c>Resolve</c> returned.</param>
    /// <param name="accessor">The ambient accessor the platform's scope is set on for the command and restored after.</param>
    /// <param name="command">The command, naming a secret the platform stated (never a name a caller of the request stated).</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <typeparam name="TResult">What the command answers.</typeparam>
    /// <returns>The manager's answer.</returns>
    /// <remarks>
    /// The platform's own secrets are rows of the system tenant, which only the system context reads (<c>sec.Secret</c> is under a tenant row policy), so the read of the value is the
    /// platform's act as the lookup of the manager is. The scope ends before this method returns: the value is used, and everything else runs, in the caller's own session.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<TResult>> ExecuteInPlatformScope<TResult>(
        this ISecretManager manager,
        IAuthenticationContextAccessor accessor,
        ISecretManagerCommand<TResult> command,
        CancellationToken cancellationToken = default)
    {
        using var platform = new SystemAuthenticationContextScope(accessor);
        return await manager.Execute<TResult>(command, cancellationToken).ConfigureAwait(false);
    }
}
