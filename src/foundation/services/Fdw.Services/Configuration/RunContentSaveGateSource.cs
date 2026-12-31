using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Configuration;

/// <summary>Where a provider gets the gate on run content.</summary>
public static class RunContentSaveGateSource
{
    /// <summary>Gets the gate registered in <paramref name="services"/>, or one that refuses every change.</summary>
    /// <param name="services">The container the provider is being built from.</param>
    /// <returns>The gate.</returns>
    public static IRunContentSaveGate From(IServiceProvider services)
        => services.GetService<IRunContentSaveGate>() is { } registered
            ? registered
            : new UnavailableRunContentSaveGate(services.GetService<ILoggerFactory>()?.CreateLogger<UnavailableRunContentSaveGate>());
}
