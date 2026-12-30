using System.Collections.Generic;
using Fdw.ServiceTypes;

namespace Fdw.Services.Apps;

/// <summary>A type of app: an option of <see cref="AppTypes"/>, which an app's row states as its <c>Implementation</c> (FDW-9993).</summary>
public interface IAppType : IServiceType
{
    /// <summary>Gets the name a person sees.</summary>
    /// <remarks>Implemented by <c>TypeOptionBase.DisplayName</c>; declared here so callers holding the interface can show it.</remarks>
    string DisplayName { get; }

    /// <summary>Gets what an app of this type is for.</summary>
    /// <remarks>Implemented by <c>TypeOptionBase.Description</c>; declared here so callers holding the interface can show it.</remarks>
    string Description { get; }

    /// <summary>Gets the services an app of this type can be made of, by their names in <see cref="AppServices"/>.</summary>
    /// <remarks>
    /// Names and not options: a type is built while the host's packages are still adding their options to <see cref="AppServices"/>, and reading that collection then would
    /// close it before they are all in.
    /// </remarks>
    IReadOnlyList<string> OfferedServices { get; }

    /// <summary>Whether an app of this type can be made of a service.</summary>
    /// <param name="serviceName">The service's name in <see cref="AppServices"/>.</param>
    /// <returns><see langword="true"/> when the type offers it.</returns>
    bool Offers(string serviceName);
}
