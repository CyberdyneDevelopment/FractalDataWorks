using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;

namespace Fdw.Services.Abstractions;

/// <summary>
/// Reads a configured member the platform itself owns: the member whose row a platform tenant owns, never one a tenant owns (FDW-9322).
/// </summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
/// <remarks>
/// <para>
/// A separate small interface rather than a member of <see cref="IDomainConfigurationProvider{TImplementationConfiguration}"/>, because a member added to that public interface
/// breaks every class that implements it. <c>DomainConfigurationProviderBase</c> implements this one, so every provider of this framework offers it; a caller holds the
/// provider as its domain interface and asks the same object for this one.
/// </para>
/// <para>
/// For the platform's own reads of what it stated, such as where this host reaches another service. The provider's Get by name answers the one row the caller's session can see,
/// and a session that sees every tenant's rows (the system context) sees a tenant's row of the same name beside the platform's, so it refuses as ambiguous or takes the tenant's.
/// This read selects by the row's owner, from <see cref="PlatformTenants"/>, and never by a list of names; a tenant's row is neither read nor counted.
/// </para>
/// <para>
/// The member comes back without what another domain supplies, such as its description: the platform reads what a member does, never what describes it, and a broken
/// description must not hide where a host reaches another service (FDW-10803). Such a member is not saved back.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPlatformOwnedReader<TImplementationConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets the platform's own member of a name.</summary>
    /// <param name="name">The member's name.</param>
    /// <param name="ct">A token to cancel the operation.</param>
    /// <returns>
    /// The implementation configured for the platform's member of that name; a failure when the read failed or when more than one platform tenant owns a member of the name
    /// (<c>ConfigurationNameAmbiguous</c>); a success with no value when the platform owns none, whatever a tenant owns. A caller tells the three apart with
    /// <see cref="AbsentValueExtensions.WhenAbsent{T}"/>.
    /// </returns>
    Task<Result<TImplementationConfiguration>> GetPlatformOwned(string name, CancellationToken ct = default);
}
