using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Users.Configuration;

namespace Fdw.Services.Users;

/// <summary>Supplies the configured Users members, and their list from the domain table alone.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IUserConfigurationProvider
    : IDomainConfigurationProvider<IUserImplementationConfiguration>,
      IDomainRecordProvider<UserDomainConfiguration>
{
    /// <summary>Changes some of a user's fields on the user as stored now, and writes it only if no other change got there first (FDW-8366).</summary>
    /// <remarks>
    /// Use it for every change to an existing user. <c>Update</c> writes the whole record it is given, so an old copy writes old values over
    /// newer ones. When another change got there first, the answer is a conflict and nothing is written; the caller may send it again.
    /// </remarks>
    /// <param name="id">The user's id.</param>
    /// <param name="change">Makes the change to the stored user, or refuses it; nothing is written when it refuses.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The user as it was written; otherwise why nothing was.</returns>
    Task<Result<IUserImplementationConfiguration>> Change(
        Guid id, Func<IUserImplementationConfiguration, Result> change, CancellationToken cancellationToken = default);

    /// <summary>Reads a user from the store and never from a cache (FDW-8366).</summary>
    /// <remarks>For a sign-in, which keeps what it reads until it ends. A failed read is a failure and is never answered from a cache.</remarks>
    /// <param name="id">The user's id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The user; null when there is none; otherwise why it could not be read.</returns>
    Task<Result<IUserImplementationConfiguration>> GetUncached(Guid id, CancellationToken cancellationToken = default);
}
