using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Commands.Data;
using Fdw.Configuration;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Outbound;
using Fdw.Services.Settings.Commands;
using Fdw.Services.Settings.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Settings;

/// <summary>
/// Default settings service type. Registers the gateway-backed ServerSetting, TenantSetting and RoleSetting providers
/// (server/tenant/role settings) and the layered IEffectiveSettingsProvider.
/// </summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(SettingsServiceTypes), "Default")]
public sealed class DefaultSettingsServiceType : SettingsServiceTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultSettingsServiceType"/> class.
    /// </summary>
    public DefaultSettingsServiceType()
        : base(
            "Default",
            "Settings:Default",
            "Default Settings Services",
            "Default server/tenant/role settings provider + layered effective-settings resolver")
    {
        // The domain providers this service type builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<RoleSettingConfigurationProvider>();
        AttachesAtStart<TenantSettingConfigurationProvider>();
        AttachesAtStart<OrganizationSettingConfigurationProvider>();
        AttachesAtStart<HomePageConfigurationProvider>();
        AttachesAtStart<ServerSettingConfigurationProvider>();

        Configuration(builder =>
        {

            builder.Services.Configure<List<ServerSettingImplementationConfiguration>>(builder.Configuration.GetSection("Settings:ServerSetting"));
            builder.Services.Configure<List<TenantSettingImplementationConfiguration>>(builder.Configuration.GetSection("Settings:TenantSetting"));
            builder.Services.Configure<List<RoleSettingImplementationConfiguration>>(builder.Configuration.GetSection("Settings:RoleSetting"));
    
                    return GenericResult<IHostApplicationBuilder>.Success(builder);
});

        // The inherited settings read the server, tenant and organization settings together (FDW-8233): a store that declares part of them is refused
        // here with a coded message, not at the first read of a run.
        Initialization((host, loggerFactory) =>
        {
            var services = host.Services;
            var server = SettingsLayer.Of(
                services.GetRequiredService<ServerSettingConfigurationProvider>(), services.GetRequiredService<IServerSettingImplementationConfigurationProvider>(), false);
            var checkedStores = InheritedSettingsContainers.Check(
                services.GetRequiredService<IConfigurationGatewayProvider>(),
                [
                    server,
                    SettingsLayer.Of(services.GetRequiredService<TenantSettingConfigurationProvider>(), services.GetRequiredService<ITenantSettingImplementationConfigurationProvider>(), true),
                    SettingsLayer.Of(services.GetRequiredService<OrganizationSettingConfigurationProvider>(), services.GetRequiredService<IOrganizationSettingImplementationConfigurationProvider>(), true),
                ],
                (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<DefaultSettingsServiceType>());
            if (checkedStores.IsFailure)
                return checkedStores.ToNewResult<IHost>();

            // The settings lists read each setting's description beside it (FDW-6208), so a store that declares the server settings declares the
            // descriptions container once, as every described domain's store does.
            var described = services.GetRequiredService<IDescriptionQueries>().DeclaredBeside(server.DataStore, server.Domain);
            return described.IsFailure ? described.ToNewResult<IHost>() : GenericResult<IHost>.Success(host);
        });

        Registration((builder, loggerFactory) =>
        {
            builder.Services.AddSingleton<IRoleSettingImplementationConfigurationProvider, RoleSettingImplementationConfigurationProvider>(sp => new RoleSettingImplementationConfigurationProvider(sp.GetRequiredService<ILogger<RoleSettingImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), SettingsServiceTypes.ConfigurationConnection, "settings", "RoleSettingConfiguration"));
            builder.Services.TryAddSingleton<RoleSettingConfigurationProvider>(sp =>
            {
                var domain = new RoleSettingConfigurationProvider(
                    sp.GetRequiredService<ILogger<RoleSettingConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), SettingsServiceTypes.ConfigurationConnection, "settings", "RoleSetting");
                domain.Register("RoleSetting", sp.GetRequiredService<IRoleSettingImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IRoleSettingConfigurationProvider>(sp => sp.GetRequiredService<RoleSettingConfigurationProvider>());

            builder.Services.AddSingleton<ITenantSettingImplementationConfigurationProvider, TenantSettingImplementationConfigurationProvider>(sp => new TenantSettingImplementationConfigurationProvider(sp.GetRequiredService<ILogger<TenantSettingImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), SettingsServiceTypes.ConfigurationConnection, "settings", "TenantSettingConfiguration"));
            builder.Services.TryAddSingleton<TenantSettingConfigurationProvider>(sp =>
            {
                var domain = new TenantSettingConfigurationProvider(
                    sp.GetRequiredService<ILogger<TenantSettingConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), SettingsServiceTypes.ConfigurationConnection, "settings", "TenantSetting");
                domain.Register("TenantSetting", sp.GetRequiredService<ITenantSettingImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<ITenantSettingConfigurationProvider>(sp => sp.GetRequiredService<TenantSettingConfigurationProvider>());

            builder.Services.AddSingleton<IOrganizationSettingImplementationConfigurationProvider, OrganizationSettingImplementationConfigurationProvider>(sp => new OrganizationSettingImplementationConfigurationProvider(sp.GetRequiredService<ILogger<OrganizationSettingImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), SettingsServiceTypes.ConfigurationConnection, "settings", "OrganizationSettingConfiguration"));
            builder.Services.TryAddSingleton<OrganizationSettingConfigurationProvider>(sp =>
            {
                var domain = new OrganizationSettingConfigurationProvider(
                    sp.GetRequiredService<ILogger<OrganizationSettingConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), SettingsServiceTypes.ConfigurationConnection, "settings", "OrganizationSetting");
                domain.Register("OrganizationSetting", sp.GetRequiredService<IOrganizationSettingImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IOrganizationSettingConfigurationProvider>(sp => sp.GetRequiredService<OrganizationSettingConfigurationProvider>());


            builder.Services.AddSingleton<IHomePageImplementationConfigurationProvider, HomePageImplementationConfigurationProvider>(sp => new HomePageImplementationConfigurationProvider(sp.GetRequiredService<ILogger<HomePageImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), SettingsServiceTypes.ConfigurationConnection, "settings", "HomePageConfiguration"));
            builder.Services.TryAddSingleton<HomePageConfigurationProvider>(sp =>
            {
                var domain = new HomePageConfigurationProvider(
                    sp.GetRequiredService<ILogger<HomePageConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), SettingsServiceTypes.ConfigurationConnection, "settings", "HomePage");
                domain.Register("HomePage", sp.GetRequiredService<IHomePageImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IHomePageConfigurationProvider>(sp => sp.GetRequiredService<HomePageConfigurationProvider>());
            builder.Services.TryAddSingleton<IHomePages>(sp => new HomePages(
                sp.GetRequiredService<IHomePageConfigurationProvider>(),
                sp.GetService<ILogger<HomePages>>()));

            builder.Services.AddSingleton<IServerSettingImplementationConfigurationProvider, ServerSettingImplementationConfigurationProvider>(sp => new ServerSettingImplementationConfigurationProvider(sp.GetRequiredService<ILogger<ServerSettingImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), SettingsServiceTypes.ConfigurationConnection, "settings", "ServerSettingConfiguration"));
            // The domain is built with its one implementation registered into it, as RoleMapping is:
            // a domain provider with nothing registered answers every read with NoImplementationProvider.
            builder.Services.TryAddSingleton<ServerSettingConfigurationProvider>(sp =>
            {
                var domain = new ServerSettingConfigurationProvider(
                    sp.GetRequiredService<ILogger<ServerSettingConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), SettingsServiceTypes.ConfigurationConnection, "settings", "ServerSetting",
                    sp.GetRequiredService<Lazy<IDescriptionWriter>>(),
                    sp.GetRequiredService<Lazy<Fdw.Services.Descriptions.IDescriptionQueries>>(),
                    // Who may write a server setting is judged from the caller (FDW-8232). A host that registers no accessor (one that writes no settings)
                    // gets a provider that refuses every server setting write with a code; it never lets one through unjudged.
                    sp.GetService<Fdw.Services.Authentication.Abstractions.Security.IAuthenticationContextAccessor>(),
                    // Who administers the platform, for a setting only a platform administrator writes (FDW-8429); asked at the write, since the
                    // roles are read through providers that read settings. A host that registers none refuses those writes.
                    new Lazy<Fdw.Services.Authentication.Abstractions.Security.ISystemRoleConfiguration?>(
                        () => sp.GetService<Fdw.Services.Authentication.Abstractions.Security.ISystemRoleConfiguration>()));
                domain.Register("ServerSetting", sp.GetRequiredService<IServerSettingImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IServerSettingConfigurationProvider>(sp => sp.GetRequiredService<ServerSettingConfigurationProvider>());

            builder.Services.TryAddSingleton<IEffectiveSettingsProvider, DefaultEffectiveSettingsProvider>();
            builder.Services.TryAddSingleton<IOutboundAddressPolicy, OutboundAddressPolicy>();
            builder.Services.TryAddSingleton<IRecipientDomainPolicy, RecipientDomainPolicy>();
            // Decides whether an administrator of one tenant may change another tenant's object (FDW-4459); it reads the settings provider above.
            builder.Services.TryAddSingleton<Fdw.Services.Multitenancy.Abstractions.ICrossTenantChangePolicy, CrossTenantChangePolicy>();
            // Says whether founding makes a default workspace (FDW-4599); it reads the settings provider above.
            builder.Services.TryAddSingleton<Fdw.Services.Multitenancy.Abstractions.IWorkspaceFoundingPolicy, WorkspaceFoundingPolicy>();
            // Says whether a join run in memory ignores case when it matches text (FDW-8053); it reads the settings provider above.
            builder.Services.TryAddSingleton<Fdw.Data.Abstractions.IInMemoryJoinPolicy, InMemoryJoinPolicy>();
            // Says whether a pipeline run may use a table that is not recorded (FDW-7988); it reads the server and tenant setting providers above, no scope opened per read.
            builder.Services.TryAddSingleton<Fdw.Data.Abstractions.IUnrecordedContainerPolicy, UnrecordedContainerPolicy>();
            // Lazy for the factories that read a setting while they build a connection or secret manager (FDW-3284): the settings are read through
            // connections, so a factory that took the provider itself would wait on the connection it is building.
            builder.Services.TryAddSingleton(sp => new Lazy<IEffectiveSettingsProvider>(() => sp.GetRequiredService<IEffectiveSettingsProvider>()));
            // The same for the description writer the server setting provider writes each setting's text with (FDW-6208): the description service reads the description language
            // through the effective settings, which read through that provider.
            builder.Services.TryAddSingleton(sp => new Lazy<IDescriptionWriter>(() => sp.GetRequiredService<IDescriptionWriter>()));
            // The search condition of the server setting list is built by the descriptions service, which reads these settings: lazy for the same reason (FDW-8147).
            builder.Services.TryAddSingleton(sp => new Lazy<Fdw.Services.Descriptions.IDescriptionQueries>(() => sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionQueries>()));
            // Scoped: it finds an organization's tenant through the organization scope, which also checks the caller's right at the organization (FDW-1579, FDW-2840).
            builder.Services.TryAddScoped<IInheritedSettings>(sp => new InheritedSettings(
                sp.GetRequiredService<IServerSettingConfigurationProvider>(),
                sp.GetRequiredService<ITenantSettingConfigurationProvider>(),
                sp.GetRequiredService<IOrganizationSettingConfigurationProvider>(),
                sp.GetRequiredService<Fdw.Services.Authorization.Abstractions.IOrganizationScope>(),
                sp.GetRequiredService<IDescriptionReader>(),
                sp.GetService<ILogger<InheritedSettings>>()));
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });

    }

}
