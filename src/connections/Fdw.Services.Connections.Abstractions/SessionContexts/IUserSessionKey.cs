using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>
/// One key a host adds to the session of a database connection that acts for a person, beside who the person is and the tenant they act in: something its row policies read that the tables they can reach do
/// not say. Registered with <c>AddUserSessionKey</c>.
/// </summary>
public interface IUserSessionKey
{
    /// <summary>Gets the key's name in the session: letters and digits, beginning with a letter, and none of the names the framework sets itself.</summary>
    string Name { get; }

    /// <summary>Reads the key's value for a person.</summary>
    /// <remarks>
    /// It is asked again after ten seconds, so what it says is in force within that time. The connection that reads it cannot be the person's, whose session waits for the
    /// value: read it in the system's context. A read made as the person is refused.
    /// </remarks>
    /// <param name="userId">The person.</param>
    /// <param name="tenantId">The tenant they act in, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// The value, plain ASCII of at most 8000 characters, and an empty one for a person there is nothing to say of; or the failure, which fails the command that needed the
    /// value.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<string>> ValueOf(Guid userId, Guid? tenantId, CancellationToken cancellationToken = default);
}
