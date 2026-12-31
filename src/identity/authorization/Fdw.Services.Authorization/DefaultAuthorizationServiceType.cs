using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Abstractions;
using Fdw.Conventions;
using Fdw.Collections;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Services.Abstractions;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Authorization;
using Fdw.Services.Authorization.Commands;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.Logging;
using Fdw.Services.Authorization.SystemRoleConfiguration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using IAspNetAuthorizationHandler = Microsoft.AspNetCore.Authorization.IAuthorizationHandler;
using IAspNetAuthorizationPolicyProvider = Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider;
using Fdw.Results;
using Fdw.ServiceTypes;

namespace Fdw.Services.Authorization;

/// <summary>
/// Default authorization service type that registers <see cref="IFrameworkAuthorizationService"/>
/// and ASP.NET Core authorization bridge components with the dependency injection container.
/// </summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(AuthorizationServiceTypes), "Default")]
public sealed class DefaultAuthorizationServiceType : AuthorizationTypeBase<IGenericService, IAuthorizationFactory>
{
    // The read caps of one person's authorization (FDW-7103), by the key a host states them under (Authorization:Default): the most grant rows their roles
    // may hold and the most role assignments, each a lookup that carries a key per row. A host changes one with ServiceTypeDefaults.Override before Register.
    private static readonly IReadOnlyDictionary<string, object> Defaults = new Dictionary<string, object>(StringComparer.Ordinal)
    {
        ["MaxGrantRows"] = 20000,
        ["MaxRoleAssignments"] = 1000,
    };

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> DeclaredDefaults => Defaults;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultAuthorizationServiceType"/> class.
    /// </summary>
#pragma warning disable FDW006 // sequential DI registration for authorization infrastructure
    [ConventionOverride(MaxMethodLines = 80)]  // Sequential DI registration for authorization infrastructure — one statement per service.
    public DefaultAuthorizationServiceType()
        : base(
            "Default",
            "Authorization:Default",
            "Default Authorization",
            "Default authorization service with ASP.NET Core policy bridge and database-backed permissions",
            defaultContainerName: "Role")
    {
        // The domain providers this service type builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<RoleConfigurationProvider>();
        AttachesAtStart<UserRoleConfigurationProvider>();
        AttachesAtStart<OrganizationRoleConfigurationProvider>();
        AttachesAtStart<PermissionConfigurationProvider>();
        AttachesAtStart<RolePermissionConfigurationProvider>();
        AttachesAtStart<IRoleMappingConfigurationProvider>();

        // The permission, role and organization role providers write each description with the descriptions writer, in the unit of the write (FDW-6208): a host that registered this service
        // type without the Descriptions service type is refused at Initialize with a coded message, never given a provider that fails on its first save.
        Requires<Fdw.Services.Descriptions.IDescriptionWriter>(AuthorizationDescriptionsRegistrationLog<ServiceRequirement>.DescriptionWriterNotRegistered);

        // The role, permission and organization role lists search the descriptions and read each one's own in their one query (FDW-8145, FDW-8147): a store that
        // holds one of those tables and declares no descriptions is refused here, not at the first list.
        Initialization((host, loggerFactory) =>
        {
            // The system role mapping is read once, here, where the store is there: a host with no administrator role named stops at start (the read throws and the host does not start),
            // and every later ask is answered from what was read.
            _ = host.Services.GetRequiredService<ISystemRoleConfiguration>().AdminRoleName;

            var queries = host.Services.GetRequiredService<Fdw.Services.Descriptions.IDescriptionQueries>();
            var declared = queries.DeclaredBeside(AuthorizationServiceTypes.ConfigurationConnection, "Role");
            if (declared.IsSuccess)
                declared = queries.DeclaredBeside(AuthorizationServiceTypes.ConfigurationConnection, "Permission");
            if (declared.IsSuccess)
                declared = queries.DeclaredBeside(AuthorizationServiceTypes.ConfigurationConnection, "OrganizationRole");

            return !declared.IsSuccess ? declared.PassUp<IHost>() : Result<IHost>.Succeeded(host);
        });

        Registration((builder, loggerFactory) =>
        {
            var limitsLogger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<DefaultAuthorizationServiceType>();
            var maxGrantRows = DeclaredSetting.ConfiguredCount(builder, ConfigurationKey, this, "MaxGrantRows", limitsLogger);
            if (!maxGrantRows.HasSucceeded(out var maxGrantRowsValue))
                return maxGrantRows.PassUp<IHostApplicationBuilder>();

            var maxRoleAssignments = DeclaredSetting.ConfiguredCount(builder, ConfigurationKey, this, "MaxRoleAssignments", limitsLogger);
            if (!maxRoleAssignments.HasSucceeded(out var maxRoleAssignmentsValue))
                return maxRoleAssignments.PassUp<IHostApplicationBuilder>();

            builder.Services.TryAddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();
            builder.Services.TryAddSingleton<IUserPermissions>(sp =>
                new UserPermissions(
                    sp.GetRequiredService<IUserPermissionGrants>(),
                    sp.GetRequiredService<IAuthenticationContextAccessor>(),
                    sp.GetService<ILoggerFactory>()?.CreateLogger<UserPermissions>(),
                    sp.GetRequiredService<IOrgAccessProvider>()));

            builder.Services.TryAddSingleton<IRoleGrants>(sp =>
                new RoleGrants(
                    sp.GetRequiredService<IRoleConfigurationProvider>(),
                    sp.GetRequiredService<IPermissionConfigurationProvider>(),
                    sp.GetRequiredService<IRolePermissionConfigurationProvider>(),
                    sp.GetRequiredService<IAuthenticationContextAccessor>(),
                    sp.GetService<ILoggerFactory>()?.CreateLogger<RoleGrants>()));

            builder.Services.TryAddSingleton<IGrantRule>(sp =>
                new GrantRule(
                    sp.GetRequiredService<IRoleGrants>(),
                    sp.GetRequiredService<IAuthenticationContextAccessor>(),
                    sp.GetService<ILoggerFactory>()?.CreateLogger<GrantRule>()));

            // The rule for whether a caller may act on a thing at its place in the scope tree (FDW-2327). TryAdd, so a host or
            // package that registers its own rule first keeps it: another policy is another implementation, not an edit here.
            builder.Services.TryAddSingleton<IScopeAuthority>(sp =>
                new HierarchyScopeAuthority(
                    sp.GetRequiredService<IAuthenticationContextAccessor>(),
                    sp.GetRequiredService<IUserPermissions>(),
                    sp.GetRequiredService<ISystemRoleConfiguration>(),
                    sp.GetService<ILoggerFactory>()?.CreateLogger<HierarchyScopeAuthority>()));

            builder.Services.TryAddSingleton<IUserRoleAssignment>(sp =>
                new UserRoleAssignment(
                    sp.GetRequiredService<IRoleConfigurationProvider>(),
                    sp.GetRequiredService<IUserRoleConfigurationProvider>(),
                    sp.GetService<ILoggerFactory>()?.CreateLogger<UserRoleAssignment>()));

            // Scoped, not singleton: it reads the tenants, and ITenantProvider is registered per scope.
            builder.Services.TryAddScoped<IPlatformAdministratorGuard>(sp =>
                new PlatformAdministratorGuard(
                    sp.GetRequiredService<ISystemRoleConfiguration>(),
                    sp.GetRequiredService<ITenantProvider>(),
                    sp.GetRequiredService<IRoleConfigurationProvider>(),
                    sp.GetRequiredService<IUserRoleConfigurationProvider>(),
                    sp.GetService<ILoggerFactory>()?.CreateLogger<PlatformAdministratorGuard>()));

            // Scoped for the same reason: it reads the tenants.
            builder.Services.TryAddScoped<IPermissionHolders>(sp =>
                new PermissionHolders(
                    sp.GetRequiredService<IRoleConfigurationProvider>(),
                    sp.GetRequiredService<IPermissionConfigurationProvider>(),
                    sp.GetRequiredService<IRolePermissionConfigurationProvider>(),
                    sp.GetRequiredService<IUserRoleConfigurationProvider>(),
                    sp.GetRequiredService<ITenantProvider>(),
                    sp.GetRequiredService<TenantOrgAccessConfigurationProvider>(),
                    sp.GetRequiredService<IAuthenticationContextAccessor>(),
                    sp.GetService<ILoggerFactory>()?.CreateLogger<PermissionHolders>()));

            builder.Services.TryAddSingleton<IFrameworkAuthorizationService, DefaultAuthorizationService>();

            builder.Services.AddSingleton<IAspNetAuthorizationPolicyProvider, FdwAuthorizationPolicyProvider>();
            builder.Services.AddSingleton<IAspNetAuthorizationHandler, FrameworkPermissionHandler>();

            builder.Services.AddAuthorization();


            builder.Services.AddSingleton<IRoleImplementationConfigurationProvider, RoleImplementationConfigurationProvider>(sp => new RoleImplementationConfigurationProvider(sp.GetRequiredService<ILogger<RoleImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthorizationServiceTypes.ConfigurationConnection, "authz", "RoleConfiguration"));
            // Why also the generic form: DefaultAuthorizationService asks for
            // IImplementationConfigurationProvider<T>, and DI registers exactly the service type it is
            // given -- a named interface that EXTENDS the generic one does not satisfy a request for the
            // generic one. Registering only the named form left the service unresolvable, which surfaced
            // three domains later as "Unable to resolve service for type ... while attempting to activate
            // DefaultAuthorizationService".
            builder.Services.TryAddSingleton<IImplementationConfigurationProvider<IRoleImplementationConfiguration>>(
                sp => sp.GetRequiredService<IRoleImplementationConfigurationProvider>());
            builder.Services.TryAddSingleton<RoleConfigurationProvider>(sp =>
            {
                var domain = new RoleConfigurationProvider(
                    sp.GetRequiredService<ILogger<RoleConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthorizationServiceTypes.ConfigurationConnection, "authz", "Role",
                    sp.GetRequiredService<IUserRoleConfigurationProvider>(),
                    sp.GetRequiredService<IRolePermissionConfigurationProvider>(),
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionWriter>(),
                    sp.GetRequiredService<Fdw.Services.Descriptions.Abstractions.IDescriptionReader>(),
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionQueries>());
                domain.Register("Role", sp.GetRequiredService<IRoleImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IRoleConfigurationProvider>(sp => sp.GetRequiredService<RoleConfigurationProvider>());



            builder.Services.AddSingleton<IUserRoleImplementationConfigurationProvider, UserRoleImplementationConfigurationProvider>(sp => new UserRoleImplementationConfigurationProvider(sp.GetRequiredService<ILogger<UserRoleImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthorizationServiceTypes.ConfigurationConnection, "authz", "UserRoleConfiguration"));
            builder.Services.TryAddSingleton<UserRoleConfigurationProvider>(sp =>
            {
                var domain = new UserRoleConfigurationProvider(
                    sp.GetRequiredService<ILogger<UserRoleConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthorizationServiceTypes.ConfigurationConnection, "authz", "UserRole");
                domain.Register("UserRole", sp.GetRequiredService<IUserRoleImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IUserRoleConfigurationProvider>(sp => sp.GetRequiredService<UserRoleConfigurationProvider>());

            // The roles one person holds, read by the person's id and not by reading every assignment (FDW-2668).
            builder.Services.TryAddSingleton<IUserRolesHeld>(sp => new UserRolesHeld(
                sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthorizationServiceTypes.ConfigurationConnection, "authz", maxRoleAssignmentsValue,
                sp.GetRequiredService<ILogger<UserRolesHeld>>()));
            builder.Services.TryAddSingleton<IUserPermissionGrants>(sp => new UserPermissionGrants(
                sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthorizationServiceTypes.ConfigurationConnection, "authz", maxGrantRowsValue,
                sp.GetRequiredService<ILogger<UserPermissionGrants>>()));

            // The roles an organization defines for its own members (FDW-1593): tenant.OrganizationRole (domain), tenant.OrganizationRoleConfiguration
            // (implementation) and tenant.OrganizationRolePermission (the cascade children).
            builder.Services.AddSingleton<IOrganizationRoleImplementationConfigurationProvider, OrganizationRoleImplementationConfigurationProvider>(sp =>
                new OrganizationRoleImplementationConfigurationProvider(
                    sp.GetRequiredService<ILogger<OrganizationRoleImplementationConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthorizationServiceTypes.ConfigurationConnection, "tenant", "OrganizationRoleConfiguration"));
            builder.Services.TryAddSingleton<OrganizationRoleConfigurationProvider>(sp =>
            {
                var domain = new OrganizationRoleConfigurationProvider(
                    sp.GetRequiredService<ILogger<OrganizationRoleConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthorizationServiceTypes.ConfigurationConnection, "tenant", "OrganizationRole",
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionWriter>(),
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionQueries>());
                domain.Register("OrganizationRole", sp.GetRequiredService<IOrganizationRoleImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IOrganizationRoleConfigurationProvider>(sp => sp.GetRequiredService<OrganizationRoleConfigurationProvider>());

            // Scoped: the organization provider they read through is scoped, as the tenant provider is.
            builder.Services.TryAddScoped<IOrganizationScope>(sp =>
                new OrganizationScope(
                    sp.GetRequiredService<IAuthenticationContextAccessor>(),
                    sp.GetRequiredService<IOrganizationConfigurationProvider>(),
                    sp.GetRequiredService<IScopeAuthority>(),
                    sp.GetService<ILoggerFactory>()?.CreateLogger<OrganizationScope>()));
            builder.Services.TryAddScoped<IOrganizationRoles>(sp =>
                new OrganizationRoles(
                    sp.GetRequiredService<IOrganizationScope>(),
                    sp.GetRequiredService<IOrganizationRoleConfigurationProvider>(),
                    sp.GetRequiredService<TenantOrgAccessConfigurationProvider>(),
                    sp.GetRequiredService<IGrantRule>(),
                    sp.GetService<ILoggerFactory>()?.CreateLogger<OrganizationRoles>()));
            // Scoped, as the other organization services are: acts for the tenant that owns a new organization (FDW-1758).
            builder.Services.TryAddScoped<IOrganizationBootstrap>(sp =>
                new OrganizationBootstrap(
                    sp.GetRequiredService<IOrganizationRoleConfigurationProvider>(),
                    sp.GetRequiredService<TenantOrgAccessConfigurationProvider>(),
                    sp.GetRequiredService<IGrantRule>(),
                    sp.GetService<ILoggerFactory>()?.CreateLogger<OrganizationBootstrap>()));
            // What this domain makes with a new tenant's default organization. The organization writer finds it by the part's name.
            builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<ICreatedWith<NewOrganization>, StartingRolesOfDefaultOrganization>());
            builder.Services.TryAddScoped<IOrganizationMembers>(sp =>
                new OrganizationMembers(
                    sp.GetRequiredService<IOrganizationScope>(),
                    sp.GetRequiredService<IOrganizationRoles>(),
                    sp.GetRequiredService<TenantOrgAccessConfigurationProvider>(),
                    sp.GetRequiredService<IGrantRule>(),
                    sp.GetService<ILoggerFactory>()?.CreateLogger<OrganizationMembers>()));


            builder.Services.AddSingleton<IPermissionImplementationConfigurationProvider, PermissionImplementationConfigurationProvider>(sp => new PermissionImplementationConfigurationProvider(sp.GetRequiredService<ILogger<PermissionImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthorizationServiceTypes.ConfigurationConnection, "authz", "PermissionConfiguration"));
            builder.Services.TryAddSingleton<IImplementationConfigurationProvider<IPermissionImplementationConfiguration>>(
                sp => sp.GetRequiredService<IPermissionImplementationConfigurationProvider>());
            builder.Services.TryAddSingleton<PermissionConfigurationProvider>(sp =>
            {
                var domain = new PermissionConfigurationProvider(
                    sp.GetRequiredService<ILogger<PermissionConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthorizationServiceTypes.ConfigurationConnection, "authz", "Permission",
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionWriter>(),
                    sp.GetRequiredService<Fdw.Services.Descriptions.Abstractions.IDescriptionReader>(),
                    sp.GetRequiredService<Fdw.Services.Descriptions.IDescriptionQueries>());
                domain.Register("Permission", sp.GetRequiredService<IPermissionImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IPermissionConfigurationProvider>(sp => sp.GetRequiredService<PermissionConfigurationProvider>());


            builder.Services.AddSingleton<IRolePermissionImplementationConfigurationProvider, RolePermissionImplementationConfigurationProvider>(sp => new RolePermissionImplementationConfigurationProvider(sp.GetRequiredService<ILogger<RolePermissionImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthorizationServiceTypes.ConfigurationConnection, "authz", "RolePermissionConfiguration"));
            builder.Services.TryAddSingleton<IImplementationConfigurationProvider<IRolePermissionImplementationConfiguration>>(
                sp => sp.GetRequiredService<IRolePermissionImplementationConfigurationProvider>());
            builder.Services.TryAddSingleton<RolePermissionConfigurationProvider>(sp =>
            {
                var domain = new RolePermissionConfigurationProvider(
                    sp.GetRequiredService<ILogger<RolePermissionConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthorizationServiceTypes.ConfigurationConnection, "authz", "RolePermission");
                domain.Register("RolePermission", sp.GetRequiredService<IRolePermissionImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IRolePermissionConfigurationProvider>(sp => sp.GetRequiredService<RolePermissionConfigurationProvider>());


            // Hands over the gateway provider, not a gateway. Resolving one here meant .Value! on a
            // result that can fail — a null-forgive that turns "no gateway for this connection" into
            // a NullReferenceException at the first query instead of a named failure at the read.
            builder.Services.TryAddSingleton<TenantOrgAccessConfigurationProvider>(sp =>
                new TenantOrgAccessConfigurationProvider(
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    sp.GetService<ILogger<TenantOrgAccessConfigurationProvider>>()));

            builder.Services.TryAddSingleton<IOrgAccessProvider>(sp =>
                new DefaultOrgAccessProvider(
                    sp.GetRequiredService<TenantOrgAccessConfigurationProvider>(),
                    sp.GetService<ILogger<DefaultOrgAccessProvider>>()));

            builder.Services.AddSingleton<ISystemRoleMappingConfigurationProvider, SystemRoleMappingConfigurationProvider>(sp => new SystemRoleMappingConfigurationProvider(sp.GetRequiredService<ILogger<SystemRoleMappingConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthorizationServiceTypes.ConfigurationConnection, "authz", "SystemRoleMappingConfiguration"));

            // Why the domain provider and not the implementation one: the domain row names which
            // mapping this host runs, and routing to it is the domain provider's job. Reading the
            // implementation directly would name one in code and make the record decorative.
            builder.Services.TryAddSingleton<IRoleMappingConfigurationProvider>(sp =>
            {
                var domain = new RoleMappingConfigurationProvider(
                    sp.GetRequiredService<ILogger<RoleMappingConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthorizationServiceTypes.ConfigurationConnection, "authz", "RoleMapping");
                domain.Register("System", sp.GetRequiredService<ISystemRoleMappingConfigurationProvider>());
                return domain;
            });

            // Why the read is handed over and not made here: resolving this singleton must read nothing, because a host's container is resolved before the store is there (a
            // composition test, the Endpoints phase mapping its routes). DefaultSystemRoleConfiguration reads the row the first time a name is asked for and throws when no administrator
            // role is named; Initialize below asks once, so the process fails at startup instead of at the first authorization check.
            builder.Services.TryAddSingleton<ISystemRoleConfiguration>(sp =>
                new DefaultSystemRoleConfiguration(
                    () => ReadSystemRoleMapping(sp),
                    sp.GetService<ILogger<DefaultSystemRoleConfiguration>>()));

            DefaultAuthorizationServiceTypeLog<DefaultAuthorizationServiceType>.Registered(
                (loggerFactory?.CreateLogger("Fdw.Services.Authorization.DefaultAuthorizationServiceType") ?? NullLogger.Instance).ForOwner<DefaultAuthorizationServiceType>());

            return Result<IHostApplicationBuilder>.Succeeded(builder);

        });

        Configuration(builder =>
        {

            builder.Services.AddOptions<List<RoleImplementationConfiguration>>()
                .BindConfiguration("Roles");
            builder.Services.AddOptions<List<PermissionImplementationConfiguration>>()
                .BindConfiguration("Permissions");
            builder.Services.AddOptions<List<UserRoleImplementationConfiguration>>()
                .BindConfiguration("UserRoles");
    
                    return Result<IHostApplicationBuilder>.Succeeded(builder);
});

    }

    // Why blocking: this runs inside a DI factory, which cannot await, and the value is needed to
    // decide whether the process may start at all.
    private static SystemRoleMappingConfiguration ReadSystemRoleMapping(IServiceProvider services)
    {
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger("Fdw.Services.Authorization.DefaultAuthorizationServiceType").ForOwner<DefaultAuthorizationServiceType>()
            ?? NullLogger<DefaultAuthorizationServiceType>.Instance;

        var provider = services.GetRequiredService<IRoleMappingConfigurationProvider>();

        // Why system context: this is the platform reading which role names carry system authority,
        // and it runs whenever the singleton is first resolved -- building the request pipeline,
        // or inside the first request -- so the ambient context is nobody's or a caller's. Neither is
        // the right identity for a platform lookup; without elevating, the read opened as the deny
        // principal and only worked because the row happens to be shared.
        using var systemScope = new SystemAuthenticationContextScope(services.GetRequiredService<IAuthenticationContextAccessor>());
#pragma warning disable VSTHRD002
        var result = provider.Get("SystemRoleMapping").GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
        if (!result.HasSucceeded(out var resultValue))
        {
            DefaultAuthorizationServiceTypeLog<DefaultAuthorizationServiceType>.SystemRoleMappingMissing(logger, result.CurrentMessage);
            throw new UnsuccessfulResultException(result.WithoutValue());
        }

        if (resultValue is null)
        {
            DefaultAuthorizationServiceTypeLog<DefaultAuthorizationServiceType>.SystemRoleMappingMissing(logger, result.CurrentMessage);
            throw new InvalidOperationException(
                "SystemRoleMapping is not configured in the authorization store. " +
                "Authorization cannot start without knowing which role names carry system authority.");
        }

        // The domain provider returns the implementation its row named. Anything other than the
        // System mapping here means the row names an implementation this host does not run, which is
        // a configuration fault rather than something to coerce.
        if (resultValue is not SystemRoleMappingConfiguration system)
        {
            DefaultAuthorizationServiceTypeLog<DefaultAuthorizationServiceType>.SystemRoleMappingWrongImplementation(logger, resultValue.Name);
            throw new InvalidOperationException(
                $"The RoleMapping row named implementation '{resultValue.Name}', "
                + "which is not the System role mapping. Authorization cannot start without knowing "
                + "which role names carry system authority.");
        }

        return system;
    }
}
