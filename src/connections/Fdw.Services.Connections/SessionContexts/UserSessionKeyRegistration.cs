using System;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Fdw.Services.Connections;

/// <summary>Registers the keys a host adds to the session of a connection that acts for a person.</summary>
public static class UserSessionKeyRegistration
{
    /// <summary>Adds a key. Its value is read by the one instance of <typeparamref name="TKey"/>, so what the key needs of a scope it opens itself.</summary>
    /// <typeparam name="TKey">The key.</typeparam>
    /// <param name="services">The host's services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddUserSessionKey<TKey>(this IServiceCollection services)
        where TKey : class, IUserSessionKey
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IUserSessionKey, TKey>());
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<UserSessionKeys>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, UserSessionKeysStart>());
        return services;
    }
}
