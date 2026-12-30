using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Recheck;

/// <summary>
/// Compares, after a credential is issued, the moment its holder's access was read with the endings of that holder's sign-ins (FDW-8503).
/// </summary>
/// <remarks>
/// <para>
/// A change to a user's access is stored first, and then the sign-ins issued up to that moment are ended. A credential issued after that
/// ending from access read before the change would keep the old access: the ending does not reach it. So whatever issues a credential asks
/// this before it gives the credential out.
/// </para>
/// <para>
/// The setting <see cref="AccessRecheckOption.RecheckAccessAfterIssue"/> switches the comparison off. It is on unless stated otherwise.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IAccessRecheck
{
    /// <summary>Confirms that nothing ended the user's sign-ins since the access of a credential was read.</summary>
    /// <param name="userId">The user the credential names.</param>
    /// <param name="accessReadAt">
    /// The moment from which the credential's access was read, never later than the first read; null when it was not recorded.
    /// </param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// Success when the credential may be given out: nothing ended the user's sign-ins since, or the comparison is switched off. A failure
    /// whose code chain holds <c>SignInOvertaken</c> when something did, or when the moment is not recorded. Any other failure is that of
    /// the read that could not answer, and the credential may not be given out then either.
    /// </returns>
    Task<Result> Confirm(Guid userId, DateTimeOffset? accessReadAt, CancellationToken cancellationToken = default);
}
