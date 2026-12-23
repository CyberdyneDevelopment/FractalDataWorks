using Fdw.Configuration;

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
public interface IAppLinkedConfigurationProvider<in TImplementationConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets what this provider's members are, as their app links state it. It is stored, so it does not change once a link exists.</summary>
    string AppLinkKind { get; }

    /// <summary>Gets the app links of this provider's members.</summary>
    IConfigurationAppLinks AppLinks { get; }
}
