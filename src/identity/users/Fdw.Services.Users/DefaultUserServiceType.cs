using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Data.Abstractions;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Users.Abstractions;
using Fdw.Services.Users.Commands;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Models;
using Fdw.Services.Users.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Services.Users;

/// <summary>
/// Default user service type that registers user stores and credential validation
/// with the dependency injection container.
/// </summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(UserServiceTypes), "Default")]
public sealed class DefaultUserServiceType : UserServiceTypeBase
{
    // The users domain's caps (FDW-7103), by the key a host states them under (Users:Default): the most tenant memberships one person may hold for a read
    // (a lookup that carries a key per membership), and the most and default page size of an account's sign-in list. A host changes one with
    // ServiceTypeDefaults.Override before Register.
    private static readonly IReadOnlyDictionary<string, object> Defaults = new Dictionary<string, object>(StringComparer.Ordinal)
    {
        ["MaxMemberships"] = 1000,
        ["SignInPageMaxTake"] = 200,
        ["SignInPageDefaultTake"] = 50,

        // Whether a tenant's administrator may use its own tenant as the audience of its users (FDW-8386); a platform administrator always may.
        ["TenantAdministratorsSetOwnAudience"] = false,
    };

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> DeclaredDefaults => Defaults;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultUserServiceType"/> class.
    /// </summary>
    public DefaultUserServiceType()
        : base(
            "Default",
            "Users:Default",
            "Default User Services",
            "Default user management services with credential validation and role-based access control")
    {
        // The domain providers this service type builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<UsersServiceConfigurationProvider>();
        AttachesAtStart<UserConfigurationProvider>();
        AttachesAtStart<UserTenantConfigurationProvider>();
        AttachesAtStart<UserPreferenceConfigurationProvider>();

        Registration((builder, loggerFactory) =>
        {
            var limitsLogger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<DefaultUserServiceType>();
            var maxMemberships = DeclaredSetting.ConfiguredCount(builder, ConfigurationKey, this, "MaxMemberships", limitsLogger);
            if (!maxMemberships.IsSuccess)
                return maxMemberships.ToNewResult<IHostApplicationBuilder>();

            var signInMaxTake = DeclaredSetting.ConfiguredCount(builder, ConfigurationKey, this, "SignInPageMaxTake", limitsLogger);
            if (!signInMaxTake.IsSuccess)
                return signInMaxTake.ToNewResult<IHostApplicationBuilder>();

            var signInDefaultTake = DeclaredSetting.ConfiguredCount(builder, ConfigurationKey, this, "SignInPageDefaultTake", limitsLogger);
            if (!signInDefaultTake.IsSuccess)
                return signInDefaultTake.ToNewResult<IHostApplicationBuilder>();

            var ownAudience = DeclaredSetting.ConfiguredFlag(builder, ConfigurationKey, this, "TenantAdministratorsSetOwnAudience", limitsLogger);
            if (!ownAudience.IsSuccess)
                return ownAudience.ToNewResult<IHostApplicationBuilder>();

            builder.Services.AddSingleton(new UserAudiencePolicy(ownAudience.Value));
            builder.Services.TryAddSingleton(new UserSignInPaging(signInDefaultTake.Value, signInMaxTake.Value));
            builder.Services.AddSingleton<IUsersServiceImplementationConfigurationProvider, UsersServiceImplementationConfigurationProvider>(sp => new UsersServiceImplementationConfigurationProvider(sp.GetRequiredService<ILogger<UsersServiceImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), UserServiceTypes.ConfigurationConnection, "usr", "UsersServiceConfiguration"));
            builder.Services.TryAddSingleton<UsersServiceConfigurationProvider>(sp =>
            {
                var domain = new UsersServiceConfigurationProvider(
                    sp.GetRequiredService<ILogger<UsersServiceConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), UserServiceTypes.ConfigurationConnection, "usr", "UsersService");
                domain.Register("UsersService", sp.GetRequiredService<IUsersServiceImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IUsersServiceConfigurationProvider>(sp => sp.GetRequiredService<UsersServiceConfigurationProvider>());


            builder.Services.AddSingleton<IUserImplementationConfigurationProvider, UserImplementationConfigurationProvider>(sp => new UserImplementationConfigurationProvider(sp.GetRequiredService<ILogger<UserImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), UserServiceTypes.ConfigurationConnection, "usr", "UsersConfiguration"));
            builder.Services.TryAddSingleton<UserConfigurationProvider>(sp =>
            {
                var domain = new UserConfigurationProvider(
                    sp.GetRequiredService<ILogger<UserConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), UserServiceTypes.ConfigurationConnection, "usr", "Users");
                domain.Register("Users", sp.GetRequiredService<IUserImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IUserConfigurationProvider>(sp => sp.GetRequiredService<UserConfigurationProvider>());
            builder.Services.TryAddSingleton<IUserNames>(sp => new UserNames(sp.GetRequiredService<IUserConfigurationProvider>(), sp.GetService<ILogger<UserNames>>()));


            builder.Services.AddSingleton<IUserTenantImplementationConfigurationProvider, UserTenantImplementationConfigurationProvider>(sp => new UserTenantImplementationConfigurationProvider(sp.GetRequiredService<ILogger<UserTenantImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), UserServiceTypes.ConfigurationConnection, "tenant", "UserTenantsConfiguration"));
            builder.Services.TryAddSingleton<UserTenantConfigurationProvider>(sp =>
            {
                var domain = new UserTenantConfigurationProvider(
                    sp.GetRequiredService<ILogger<UserTenantConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), UserServiceTypes.ConfigurationConnection, "tenant", "UserTenants");
                domain.Register("UserTenants", sp.GetRequiredService<IUserTenantImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IUserTenantConfigurationProvider>(sp => sp.GetRequiredService<UserTenantConfigurationProvider>());
            builder.Services.TryAddSingleton<IUserTenantsHeld>(sp => new UserTenantsHeld(sp.GetRequiredService<IConfigurationGatewayProvider>(), UserServiceTypes.ConfigurationConnection, "tenant", maxMemberships.Value, sp.GetService<ILogger<UserTenantsHeld>>()));


            builder.Services.AddSingleton<IUserPreferencesImplementationConfigurationProvider, UserPreferencesImplementationConfigurationProvider>(sp => new UserPreferencesImplementationConfigurationProvider(sp.GetRequiredService<ILogger<UserPreferencesImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), UserServiceTypes.ConfigurationConnection, "usr", "UserPreferencesConfiguration"));
            builder.Services.TryAddSingleton<UserPreferenceConfigurationProvider>(sp =>
            {
                var domain = new UserPreferenceConfigurationProvider(
                    sp.GetRequiredService<ILogger<UserPreferenceConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), UserServiceTypes.ConfigurationConnection, "usr", "UserPreferences");
                domain.Register("UserPreferences", sp.GetRequiredService<IUserPreferencesImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IUserPreferenceConfigurationProvider>(sp => sp.GetRequiredService<UserPreferenceConfigurationProvider>());


            builder.Services.TryAddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();
            builder.Services.TryAddScoped<IUserCredentialService, UserCredentialService>();

            // The workspaces domain implements the default-workspace founding and its endpoint group registers it. A host that maps these
            // endpoints without that group gets the refusing one, so it starts and a founding fails with a message (FDW-4178). The group's
            // real registration is added with AddScoped, which replaces this one whichever of the two registers first.
            builder.Services.TryAddScoped<IDefaultWorkspaceFounding, UnavailableDefaultWorkspaceFounding>();
            // The same for the tenant and organization writers, which only the SQL multitenancy type implements (FDW-4180): a single-tenant host
            // that maps the tenant endpoints starts and a write fails with a message. That type's AddScoped replaces these in either order.
            builder.Services.TryAddScoped<ITenantWriter, UnavailableTenantWriter>();
            builder.Services.TryAddScoped<IOrganizationWriter, UnavailableOrganizationWriter>();
            // Scoped: the tenant writer it uses is scoped, as the tenant provider is (FDW-1578).
            builder.Services.TryAddScoped<ITenantFounding>(sp =>
                new TenantFounding(
                    sp.GetRequiredService<ITenantWriter>(),
                    sp.GetRequiredService<IOrganizationWriter>(),
                    sp.GetRequiredService<IDefaultWorkspaceFounding>(),
                    sp.GetRequiredService<IWorkspaceFoundingPolicy>(),
                    sp.GetRequiredService<IUserConfigurationProvider>(),
                    sp.GetRequiredService<IUserTenantConfigurationProvider>(),
                    sp.GetRequiredService<IGrantRule>(),
                    sp.GetRequiredService<IUserRoleAssignment>(),
                    sp.GetService<ILoggerFactory>()?.CreateLogger<TenantFounding>()));
            // Scoped, as the writer and bootstrap it uses are (FDW-1758).
            builder.Services.TryAddScoped<IOrganizationFounding>(sp =>
                new OrganizationFounding(
                    sp.GetRequiredService<IOrganizationWriter>(),
                    sp.GetRequiredService<IDefaultWorkspaceFounding>(),
                    sp.GetRequiredService<IWorkspaceFoundingPolicy>(),
                    sp.GetRequiredService<IOrganizationConfigurationProvider>(),
                    sp.GetRequiredService<IOrganizationBootstrap>(),
                    sp.GetRequiredService<IUserConfigurationProvider>(),
                    sp.GetRequiredService<ITenantProvider>(),
                    sp.GetRequiredService<ITenantAccess>(),
                    sp.GetService<ILoggerFactory>()?.CreateLogger<OrganizationFounding>()));
            return GenericResult<IHostApplicationBuilder>.Success(builder);
        });

        // Every API key carries its user's audience (FDW-8366), read from the users table: a store that declares the users table without the audience column is
        // refused here with a coded message. Read without it, every user would look like one with no audience.
        Initialization((host, loggerFactory) =>
        {
            var declared = UserAudienceColumn.Check(
                host.Services.GetRequiredService<IConfigurationGatewayProvider>(), UserServiceTypes.ConfigurationConnection, "usr", "UsersConfiguration",
                (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<DefaultUserServiceType>());
            return declared.IsFailure ? declared.ToNewResult<IHost>() : GenericResult<IHost>.Success(host);
        });
    }

}
