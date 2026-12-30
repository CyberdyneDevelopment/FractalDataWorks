using Fdw.Services.Authentication.Flow;
using System.Diagnostics.CodeAnalysis;
using Fdw.Abstractions;
using Fdw.Collections;
using Fdw.Services;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authentication.Binding;
using Fdw.Services.ExternalIdentityProviders.Binding;
using Fdw.ServiceTypes;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Execution;
using Fdw.Services.Authentication.Abstractions.Recheck;
using Fdw.Services.Authentication.Execution;
using Fdw.Services.Authentication.Recheck;
using Fdw.Services.Authentication.Abstractions.Sessions;
using Fdw.Services.Authentication.Abstractions.SignIns;
using Fdw.Services.Authentication.Sessions;
using Fdw.Services.Authentication.SignIns;
using Fdw.Services.Authentication.Steps;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Authentication.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Security.Encryption;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Linq;
using Fdw.Services.Authorization;
using Microsoft.Extensions.Hosting;

namespace Fdw.Services.Authentication.Flow;

/// <summary>
/// Every step a flow can name.
/// </summary>
/// <remarks>
/// <para>
/// One collection, whatever a step contributes. Splitting it per contribution would buy compile-time
/// typing and cost the open set — it breaks any step contributing two things, and forces a per-stage
/// configuration schema instead of the flat ordered list that keeps a flow readable. What a step
/// needs is checked when the flow loads instead, which catches the same mistakes earlier and by
/// name.
/// </para>
/// <para>
/// A package declaring a step and being referenced is what makes it selectable — there is no
/// registry to edit and no switch to extend. Removing the reference makes every flow naming that
/// step fail at startup rather than silently doing less than it used to.
/// </para>
/// </remarks>
[ExcludeFromCodeCoverage]
[ServiceTypeCollection(
    typeof(AuthenticationStepTypeBase<IGenericService, IServiceFactory<IGenericService, IServiceConfiguration>>),
    typeof(IAuthenticationStepType),
    typeof(AuthenticationStepTypes),
    ServiceCategory = "AuthenticationStep")]
public partial class AuthenticationStepTypes : ServiceTypeCollectionBase<
    AuthenticationStepTypeBase<IGenericService, IServiceFactory<IGenericService, IServiceConfiguration>>,
    IAuthenticationStepType>
{
    /// <summary>
    /// Registers what a flow needs beyond the step options themselves.
    /// </summary>
    /// <remarks>
    /// The resolver, the flow provider and the runner are one registration each for the whole
    /// collection, so they belong here rather than in an application's startup — a host that had to
    /// call an AddXxx of its own is a host the next one has to remember to copy.
    /// </remarks>
    static AuthenticationStepTypes()
    {
        // The domain providers this collection builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<AuthenticationFlowConfigurationProvider>();
        AttachesAtStart<ExternalIdentityConfigurationProvider>();

        var collectOptions = RegisterFunc;

        // The flow provider writes each flow's description with the descriptions writer, in the unit of the write (FDW-6208): a host that registered this collection
        // without the Descriptions service type is refused here with a coded message, never given a provider that fails on its first save.
        Requires<IDescriptionWriter>(AuthenticationFlowDescriptionsRegistrationLog<ServiceRequirement>.DescriptionWriterNotRegistered);

        // The authentication flow list is searched by the descriptions in its one query (FDW-8147): a store that holds the authentication flow table and declares no descriptions is
        // refused here, not at the first list. The collection's own initialization runs first.
        var initializeOptions = InitializationFunc;
        Initialization((host, loggerFactory) =>
        {
            var initialized = initializeOptions(host, loggerFactory);
            if (!initialized.HasSucceeded(out _))
                return initialized;

            var declared = host.Services.GetRequiredService<IDescriptionQueries>().DeclaredBeside(ConfigurationConnection, "AuthenticationFlow");
            return !declared.IsSuccess ? declared.PassUp<IHost>() : Result<IHost>.Succeeded(host);
        });

        Registration((builder, loggerFactory) =>
        {
            collectOptions?.Invoke(builder, loggerFactory);

            builder.Services.TryAddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();
            // The levels are the deployment's, declared by the packages the host references; read when
            // the policy is first asked for, after every referenced option has joined the collection.
            builder.Services.TryAddSingleton<IAcrPolicy>(sp => new StandardAcrPolicy(
                AssuranceLevels.All(), sp.GetService<ILogger<StandardAcrPolicy>>()));

            // What the shipped steps take beyond their own registration. A step is activated on
            // demand, so a dependency missing here fails at the first login that names the step,
            // never at startup - which is why these were found one deploy at a time.
            //
            // Singletons (FDW-4640): a step is one instance for the process and captures these at Initialize, which runs against the root provider. Each is stateless, built from
            // singletons only, and reads who is acting from the ambient accessor (a singleton that follows the async flow) and the tenant from what Execute is handed, so one
            // instance serves every login and two logins at once never share anything. A service that does have per-request dependencies is handed to the step by the runner
            // instead (IRequestBoundAuthenticationStep).
            builder.Services.TryAddSingleton<ITenantResolver, UserTenantResolver>();
            builder.Services.TryAddSingleton<IIssuanceEligibility, UserAccountEligibility>();

            // Scoped with the tenant resolver it reads through. The step lookup is the collection, the
            // same registry the runner and the flow provider are handed.
            builder.Services.TryAddScoped<ISignInMethodAdmission>(sp => new SignInMethodAdmission(
                sp.GetRequiredService<IAuthenticationFlowProvider>(),
                sp.GetRequiredService<ITenantResolver>(),
                sp.GetRequiredService<IUserPermissions>(),
                sp.GetRequiredService<IAuthenticationContextAccessor>(),
                name => AuthenticationStepTypes.ByName(name) as IAuthenticationStep,
                sp.GetService<ILogger<SignInMethodAdmission>>()));

            // What an administration console changes flows through. Scoped for the same reason: it
            // resolves the flow a change is made to through the collection, and reloads the singleton
            // flow provider so the change is enforced on this host without a restart (FDW-912).
            builder.Services.TryAddScoped<AuthenticationFlowAdministration>(sp => new AuthenticationFlowAdministration(
                sp.GetRequiredService<IAuthenticationFlowConfigurationProvider>(),
                sp.GetRequiredService<IAuthenticationFlowProvider>(),
                sp.GetRequiredService<IDescriptionReader>(),
                sp.GetRequiredService<IPermissionConfigurationProvider>(),
                sp.GetRequiredService<IRolePermissionConfigurationProvider>(),
                sp.GetRequiredService<ITenantResolver>(),
                sp.GetRequiredService<IUserPermissions>(),
                sp.GetRequiredService<IAuthenticationContextAccessor>(),
                name => AuthenticationStepTypes.ByName(name) as IAuthenticationStep,
                () => AuthenticationStepTypes.All().Values.OfType<IAuthenticationStep>(),
                sp.GetService<ILogger<AuthenticationFlowAdministration>>()));
            builder.Services.TryAddScoped<IAuthenticationFlowAdministration>(sp => sp.GetRequiredService<AuthenticationFlowAdministration>());
            // The flow list searches through the same administration (FDW-8147).
            builder.Services.TryAddScoped<IAuthenticationFlowSearch>(sp => sp.GetRequiredService<AuthenticationFlowAdministration>());

            // Why a cache lifetime rather than a key held for the process lifetime: a secret manager is not
            // always a cheap local read (Azure Key Vault is a network round trip), so the key is reused
            // between calls, but it expires so a rotation takes effect without a restart.
            builder.Services.TryAddSingleton<IEncryptionCommandExecutor>(sp =>
                new AesGcmEncryptionCommandExecutor(
                    sp.GetRequiredService<ISecretManagerProvider>(),
                    sp.GetRequiredService<IAuthenticationContextAccessor>(),
                    EncryptionKeyCacheLifetime,
                    sp.GetService<ILogger<AesGcmEncryptionCommandExecutor>>()));

            builder.Services.TryAddSingleton<IAuthenticationExecutionStore, DatabaseExecutionStore>();
            var signIns = SignInLogRegistration.Register(builder.Services, (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<AuthenticationStepTypes>());
            if (!signIns.IsSuccess)
                return signIns.PassUp<IHostApplicationBuilder>();
            builder.Services.TryAddSingleton<ISignInCaller, HttpSignInCaller>();
            builder.Services.TryAddSingleton<IAuthorizationCodeStore, DatabaseAuthorizationCodeStore>();
            // The authorization details an API key was created with (FDW-9649), in AuthDb beside the other authentication state: the key routes
            // store and list them, and a key's token carries them.
            builder.Services.TryAddSingleton<Fdw.Services.Authentication.Abstractions.Methods.IApiKeyAuthorizationDetailStore, Fdw.Services.Authentication.ApiKeys.ApiKeyAuthorizationDetailStore>();
            // How far a session's stored idle expiry may fall behind its last request before it is written
            // again (FDW-983): stated here, where the store is registered. The same value is stated where the
            // Session authentication type registers it; TryAdd keeps whichever body runs first.
            builder.Services.TryAddSingleton<ISessionStore>(sp =>
                ActivatorUtilities.CreateInstance<DatabaseSessionStore>(sp, TimeSpan.FromMinutes(1)));
            // A session a flow delivers is read back through this by whatever holds it -- the Session
            // scheme for a cookie, a SQL Server connection for each batch. Scoped because the revocation
            // deny-list it consults is; the Session authentication type states the same registration.
            builder.Services.TryAddScoped<ISessionAuthenticator, SessionAuthenticator>();
            builder.Services.TryAddSingleton<ISessionCookieDelivery, SessionCookieDelivery>();
            builder.Services.TryAddScoped<ISessionActing, SessionActing>();
            // Compares what a flow, a session or a delegation issued with the user's ended sign-ins (FDW-8503). Scoped like the revocation
            // store it asks; the Session authentication type states the same registration.
            builder.Services.TryAddScoped<IAccessRecheck, AccessRecheck>();

            builder.Services.TryAddSingleton<IAuthorizationRequestStore>(sp =>
                new InMemoryAuthorizationRequestStore(
                    sp.GetService<ILogger<InMemoryAuthorizationRequestStore>>()));

            // The two providers AuthenticationFlowProvider reads through. Consumed via
            // GetRequiredService and registered nowhere, so the flow provider could not be built -
            // it surfaced as a "No service for type" failure for its configuration provider
            // only once everything ahead of it in startup had been fixed.
            builder.Services.AddSingleton<IAuthenticationFlowImplementationConfigurationProvider, AuthenticationFlowImplementationConfigurationProvider>(sp => new AuthenticationFlowImplementationConfigurationProvider(sp.GetRequiredService<ILogger<AuthenticationFlowImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthenticationStepTypes.ConfigurationConnection, "auth", "AuthenticationFlowConfiguration"));
            builder.Services.TryAddSingleton<AuthenticationFlowConfigurationProvider>(sp =>
            {
                var domain = new AuthenticationFlowConfigurationProvider(
                    sp.GetRequiredService<ILogger<AuthenticationFlowConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthenticationStepTypes.ConfigurationConnection, "auth", "AuthenticationFlow",
                    sp.GetRequiredService<IDescriptionWriter>(),
                    sp.GetRequiredService<IDescriptionQueries>());
                domain.Register("AuthenticationFlow", sp.GetRequiredService<IAuthenticationFlowImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IAuthenticationFlowConfigurationProvider>(sp => sp.GetRequiredService<AuthenticationFlowConfigurationProvider>());

            // What the foreign-token exchange needs. A caller arriving on another authority's token
            // is bound to a local user through ExternalIdentity rows, so the binding reads its own
            // container the way every other implementation provider does.
            builder.Services.AddSingleton<IExternalIdentityImplementationConfigurationProvider, ExternalIdentityImplementationConfigurationProvider>(sp => new ExternalIdentityImplementationConfigurationProvider(sp.GetRequiredService<ILogger<ExternalIdentityImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthenticationStepTypes.ConfigurationConnection, "auth", "ExternalIdentityConfiguration"));
            builder.Services.TryAddSingleton<ExternalIdentityConfigurationProvider>(sp =>
            {
                var domain = new ExternalIdentityConfigurationProvider(
                    sp.GetRequiredService<ILogger<ExternalIdentityConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), AuthenticationStepTypes.ConfigurationConnection, "auth", "ExternalIdentity");
                domain.Register("ExternalIdentity", sp.GetRequiredService<IExternalIdentityImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IExternalIdentityConfigurationProvider>(sp => sp.GetRequiredService<ExternalIdentityConfigurationProvider>());

            // Whoever writes an external-identity binding has to be able to ask which issuers this
            // deployment can resolve; the collection above is what knows.
            builder.Services.TryAddSingleton<IExternalIssuerCatalog, ExternalIssuerCatalog>();

            builder.Services.TryAddSingleton<IPrincipalBinding, ExternalIdentityBinding>();

            // The presented token comes off the request, read through the HTTP context accessor at the moment it is asked, so one instance follows every request (FDW-4640).
            builder.Services.TryAddSingleton<IForeignTokenAccessor, HttpForeignTokenAccessor>();

            // The code and state the provider's redirect carries back are read the same way, and
            // reading them off the query string is the same for every OIDC provider - only the
            // authority a flow sends the caller to is vendor-specific.
            builder.Services.TryAddSingleton<IOidcCallbackAccessor, HttpOidcCallbackAccessor>();

            // The callback address an OIDC sign-in sends is read the same way: from the source the authority row
            // names, with the request in hand when the row names RequestHost (FDW-5730).
            builder.Services.TryAddSingleton<IOidcRedirectAddressResolver, HttpOidcRedirectAddressResolver>();

            // Singleton because it caches the authority's keys across requests and refreshes them
            // on its own schedule; a scoped one would re-fetch per request and lose the point.
            builder.Services.TryAddSingleton<ISigningKeyProvider>(sp =>
                new CachingSigningKeyProvider(
                    sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(CachingSigningKeyProvider)),
                    SigningKeyLifetime,
                    SigningKeyMinimumRefreshInterval,
                    sp.GetService<ILogger<CachingSigningKeyProvider>>()));

            builder.Services.TryAddSingleton<IAuthenticationFlowProvider>(sp =>
                new AuthenticationFlowProvider(
                    sp.GetRequiredService<IAuthenticationFlowConfigurationProvider>(),
                    sp.GetRequiredService<IAuthenticationContextAccessor>(),
                    name => AuthenticationStepTypes.ByName(name) as IAuthenticationStep,
                    sp.GetService<ILogger<AuthenticationFlowProvider>>()));

            // IPasswordCredentialAccessor and ITenantSwitchRequestAccessor are no longer registered
            // here: each moved to its own step's Registration phase in reference-servicetypes
            // (ReferenceAuthentication.PasswordCredential.Registration,
            // ReferenceAuthentication.TenantSwitch.Registration), alongside the accessor
            // implementation itself (FDW-848) -- a host that does not reference the step no longer
            // pulls in what only that step needs.
            builder.Services.AddHttpContextAccessor();

            // The runner is scoped, so its lookup binds a request-bound step to this scope's services (FDW-4640).
            builder.Services.TryAddScoped<IAuthenticationRunner>(sp => new AuthenticationRunner(
                sp.GetRequiredService<IAcrPolicy>(),
                sp.GetRequiredService<ITokenIssuer>(),
                sp.GetRequiredService<ISessionStore>(),
                sp.GetRequiredService<IAuthenticationExecutionStore>(),
                sp.GetRequiredService<IAuthenticationFlowProvider>(),
                // The collection IS the registry: a name resolves to the option that declared it.
                name => RequestBoundSteps.ForRequest(AuthenticationStepTypes.ByName(name) as IAuthenticationStep, type => sp.GetRequiredService(type)),
                sp.GetRequiredService<ITenantProvider>(),
                sp.GetRequiredService<ITenantAccess>(),
                sp.GetRequiredService<ISignInLog>(),
                sp.GetRequiredService<IAccessRecheck>(),
                sp.GetService<ILogger<AuthenticationRunner>>()));

            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });

    }

    /// <summary>
    /// The connection this domain's configuration rows are read from and written to.
    /// </summary>
    /// <remarks>
    /// PlatformConfiguration, because that is where a flow's DDL actually lives:
    /// <c>auth.AuthenticationFlow</c> and <c>auth.AuthenticationFlowStepConfiguration</c> are declared in
    /// ConfigurationDb and seeded there. This previously said ServerConfiguration, on the argument
    /// that which providers a host accepts is the host's own business — a fair argument, and it
    /// contradicted the data model, so the flow provider read a store that held no flows.
    /// <para>
    /// Moving flows to ServerConfiguration would be a coherent design, but it is a schema change
    /// with a data migration behind it, not a connection-name edit. The trusted-issuer list is the
    /// part that genuinely is per-host, and that one does read from ServerConfiguration.
    /// </para>
    /// </remarks>
    public static string ConfigurationConnection => PlatformConnection.Name;

    /// <summary>
    /// The connection the authentication runtime state is written to and read from: sessions,
    /// authorization codes and in-flight step executions. It is a connection the host declares in its
    /// <c>configurationSchema.json</c>, reached through its configuration gateway and never named by a
    /// ConfigurationDb row. The name is the host's <c>ConnectionRoles.Auth</c> declaration.
    /// </summary>
    public static string StateConnection => AuthConnection.Name;

    /// <summary>
    /// How long an authority's signing keys are held before a scheduled refresh. A deployment sets
    /// this before the host registers services.
    /// </summary>
    public static TimeSpan SigningKeyLifetime { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// The shortest time between two forced refreshes of an authority's signing keys, so a token
    /// naming an unknown key cannot make every request re-fetch the key document.
    /// </summary>
    public static TimeSpan SigningKeyMinimumRefreshInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long the key that encrypts authentication state is reused before it is read from its
    /// secret manager again, so a rotation takes effect without a restart.
    /// </summary>
    public static TimeSpan EncryptionKeyCacheLifetime { get; set; } = TimeSpan.FromMinutes(10);
}
