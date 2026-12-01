using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Settings;
using Fdw.UI.Themes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fdw.UI.Themes.Registration;

/// <summary>
/// The UI theme member of the settings domain: registers <see cref="ThemeConfigurationProvider"/>
/// and its implementation-row provider.
/// </summary>
/// <remarks>
/// Extracted from <c>ReferenceConfiguration.Endpoints.ThemeEndpointOptions.ThemeEndpoints</c> (FDW-727),
/// where this registration was entangled with being a theme-CRUD endpoint group -- any host that only
/// needed <c>ScalarDocumentation</c>'s theme lookup (every host serving API docs) had to reference the
/// whole endpoints package to get it. A host now gets just the registration by referencing this package.
/// </remarks>
[ExcludeFromCodeCoverage]
[Implementation(typeof(SettingsServiceTypes), "Theme")]
public sealed class ThemeServiceType : SettingsServiceTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeServiceType"/> class.
    /// </summary>
    public ThemeServiceType()
        : base(
            "Theme",
            "Settings:Theme",
            "UI Theme",
            "UI theme configuration read by ScalarDocumentation and the theme endpoints")
    {
        // The domain providers this service type builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<ThemeConfigurationProvider>();

        // The theme list is searched by the themes' descriptions in its one query (FDW-8147): a store that holds the theme table and declares no descriptions is
        // refused here, not at the first list.
        Initialization((host, loggerFactory) =>
        {
            var declared = host.Services.GetRequiredService<IDescriptionQueries>().DeclaredBeside(SettingsServiceTypes.ConfigurationConnection, "Theme");
            return declared.IsFailure ? declared.ToNewResult<IHost>() : GenericResult<IHost>.Success(host);
        });

        Registration((builder, loggerFactory) =>
        {
            builder.Services.AddSingleton<IThemeImplementationConfigurationProvider, ThemeImplementationConfigurationProvider>(sp => new ThemeImplementationConfigurationProvider(
                sp.GetRequiredService<ILoggerFactory>().CreateLogger<ThemeImplementationConfigurationProvider>(),
                sp.GetRequiredService<IConfigurationGatewayProvider>(),
                SettingsServiceTypes.ConfigurationConnection, "settings", "ThemeConfiguration"));

            builder.Services.TryAddSingleton<ThemeConfigurationProvider>(sp =>
            {
                var domain = new ThemeConfigurationProvider(
                    sp.GetRequiredService<ILogger<ThemeConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    SettingsServiceTypes.ConfigurationConnection, "settings", "Theme",
                    sp.GetRequiredService<IDescriptionWriter>(),
                    sp.GetRequiredService<IDescriptionQueries>(),
                    // Who may set the default theme is judged from the caller (FDW-8232); without an accessor the provider refuses every default write.
                    sp.GetService<Fdw.Services.Authentication.Abstractions.Security.IAuthenticationContextAccessor>());
                domain.Register("Theme", sp.GetRequiredService<IThemeImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IThemeConfigurationProvider>(sp => sp.GetRequiredService<ThemeConfigurationProvider>());

            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });
    }
}
