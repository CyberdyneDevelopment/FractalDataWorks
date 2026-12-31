using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;

namespace Fdw.Services.Configuration;

/// <summary>
/// Declares that the members of a domain provider can be put in apps (FDW-10000). A provider that does not implement this takes no part: the declaration is explicit, so no
/// domain's members are in an app by accident.
/// </summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
/// <remarks>
/// A member can be in several apps, so an app holds links and the member's own rows say nothing about it. The delete of a member releases its links
/// (<see cref="IConfigurationAppLinks.Release"/>) in the unit that deletes it.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IAppLinkedConfigurationProvider<in TImplementationConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets what this provider's members are, as their app links state it. It is stored, so it does not change once a link exists.</summary>
    string AppLinkKind { get; }

    /// <summary>Gets the app links of this provider's members.</summary>
    IConfigurationAppLinks AppLinks { get; }

    /// <summary>Runs a write on the member of a name, which is read from the store and held until the write ends.</summary>
    /// <param name="name">The member's name.</param>
    /// <param name="write">The write, given the member's durable id, its stored name and the unit that holds it.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The member's durable id; null when no member has the name, and nothing is written; otherwise why the write was not made.</returns>
    Task<Result<Guid?>> WriteHolding(
        string name, Func<Guid, string, ConfigurationWriteScope, Task<Result>> write, CancellationToken cancellationToken = default);
}
