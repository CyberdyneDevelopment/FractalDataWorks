using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Apps.Logging;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Apps;

/// <summary>The types of app a host knows (FDW-9993).</summary>
/// <remarks>
/// <para>
/// An app is shaped like a connection. The domain row (<c>app.App</c>) states the app's name, its slug and, as its <c>Implementation</c>, its type; <c>app.AppConfiguration</c>
/// holds the name a person sees, and <c>app.AppService</c> the services the app is made of. A package adds a type by declaring an option of this collection.
/// </para>
/// <para>
/// This collection registers the app domain provider and attaches the provider of the apps' rows to it under the name of each type; a host registers nothing itself.
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage]
[ServiceTypeCollection(typeof(AppTypeBase), typeof(IAppType), typeof(AppTypes), ServiceCategory = "App")]
public partial class AppTypes : ServiceTypeCollectionBase<AppTypeBase, IAppType>
{
    /// <summary>The connection this domain's configuration rows are read from and written to.</summary>
    public static string ConfigurationConnection => PlatformConnection.Name;

    static AppTypes()
    {
        // Built at start, so a type whose attach is refused stops the host (FDW-8314).
        AttachesAtStart<AppConfigurationProvider>();

        var registerOptions = RegisterFunc;
        Registration((builder, loggerFactory) =>
        {
            var registered = registerOptions(builder, loggerFactory);
            if (!registered.IsSuccess)
                return registered;

            builder.Services.TryAddSingleton<AppImplementationConfigurationProvider>(sp => new AppImplementationConfigurationProvider(
                sp.GetRequiredService<ILogger<AppImplementationConfigurationProvider>>(),
                sp.GetRequiredService<IConfigurationGatewayProvider>(), ConfigurationConnection, "app", "AppConfiguration"));
            builder.Services.TryAddSingleton<IAppImplementationConfigurationProvider>(sp => sp.GetRequiredService<AppImplementationConfigurationProvider>());

            builder.Services.TryAddSingleton<AppConfigurationProvider>(sp =>
            {
                var apps = new AppConfigurationProvider(
                    sp.GetRequiredService<ILogger<AppConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), ConfigurationConnection, "app", "App", "AppResource");

                // A refused attach is kept by the provider, and AttachesAtStart above stops the host with it.
                foreach (var type in Options)
                    apps.Register(type.Name, sp.GetRequiredService<AppImplementationConfigurationProvider>());

                return apps;
            });
            builder.Services.TryAddSingleton<IAppConfigurationProvider>(sp => sp.GetRequiredService<AppConfigurationProvider>());

            // Who has which app (FDW-9996). Scoped, since each call is judged for the caller of the request.
            builder.Services.TryAddScoped<IAppAccessProvider>(sp => new AppAccessProvider(
                sp.GetRequiredService<IAppConfigurationProvider>(), sp.GetRequiredService<IConfigurationGatewayProvider>(),
                new AppAccessTables(ConfigurationConnection, "app", "TenantApp", "OrganizationAppRemoval"),
                sp.GetRequiredService<IScopeAuthority>(), sp.GetRequiredService<IOrganizationScope>(), sp.GetRequiredService<IAuthenticationContextAccessor>(),
                sp.GetRequiredService<ILogger<AppAccessProvider>>()));

            // Which things are in which apps (FDW-10000). A singleton, since the domain providers that hold it are; it asks for the caller on each call.
            builder.Services.TryAddSingleton<IConfigurationAppLinks>(sp => new AppLinks(
                sp.GetRequiredService<IAppConfigurationProvider>(), sp.GetRequiredService<IConfigurationGatewayProvider>(),
                new AppLinkTables(ConfigurationConnection, "app", "AppResource", "TenantApp"),
                sp.GetRequiredService<IAuthenticationContextAccessor>(), sp.GetRequiredService<ILogger<AppLinks>>()));

            AppLog<AppTypes>.DomainProviderRegistered(
                loggerFactory?.CreateLogger<AppTypes>() ?? NullLogger<AppTypes>.Instance, string.Join(", ", Options.Select(type => type.Name)));
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });
    }
}
