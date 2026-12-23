using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Configuration;

/// <summary>Gives the providers whose members can be put in apps the links the host registered, or ones that refuse when it registered none (FDW-10000).</summary>
public static class ConfigurationAppLinksSource
{
    /// <summary>Gets the app links registered in <paramref name="services"/>, or an <see cref="UnavailableAppLinks"/> when there are none.</summary>
    /// <param name="services">The container the provider is being built from.</param>
    /// <returns>The links of the host's apps, or ones that put nothing in an app and say why.</returns>
    public static IConfigurationAppLinks From(IServiceProvider services)
    {
        return services.GetService<IConfigurationAppLinks>() is { } registered
            ? registered
            : new UnavailableAppLinks(services.GetService<ILoggerFactory>()?.CreateLogger<UnavailableAppLinks>());
    }
}
