using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Configuration;
using Fdw.Services;
using Fdw.Services.Abstractions;
using Fdw.ServiceTypes;
using Fdw.Services.Notifications.Abstractions;
using Fdw.ServiceTypes.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Linq;
using Fdw.Results;
using Microsoft.Extensions.Hosting;
using Fdw.Data.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Notifications.Logging;
using Fdw.Services.Notifications.Results;
using Fdw.Services.Notifications.Commands;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using System.Collections.Generic;

namespace Fdw.Services.Notifications;

/// <summary>
/// ServiceTypeCollection for all notification service implementations.
/// The source generator populates this with discovered [Implementation] types.
/// </summary>
/// <remarks>
/// PlatformServices runs Register(services), which invokes each option's Register phase.
/// Use <c>NotificationServiceTypes.ByName("Email")</c> to look up specific types.
/// </remarks>
[ServiceTypeCollection(
    typeof(NotificationTypeBase<IPlatformNotification, INotificationFactory<IPlatformNotification, INotificationImplementationConfiguration>, INotificationImplementationConfiguration>),
    typeof(INotificationType),
    typeof(NotificationServiceTypes),
    ServiceInterface = typeof(IPlatformNotification),
    ConfigurationInterface = typeof(INotificationConfiguration),
    ProviderType = typeof(NotificationServiceProvider),
    ProviderInterface = typeof(INotificationServiceProvider),
    ServiceCategory = "Notification")]
public partial class NotificationServiceTypes
    : ServiceTypeCollectionBase<
        NotificationTypeBase<IPlatformNotification, INotificationFactory<IPlatformNotification, INotificationImplementationConfiguration>, INotificationImplementationConfiguration>,
        INotificationType>
{
    /// <summary>
    /// The connection this domain's configuration rows are read from and written to.
    /// </summary>
    public static string ConfigurationConnection => PlatformConnection.Name;

    // Configure(), Register() and Initialize() are source-generated

    /// <summary>
    /// Sets this collection's Register body: the option collect, then this domain's provider.
    /// </summary>
    /// <remarks>
    /// The provider is one registration for the whole collection and this declaration already names it,
    /// so the body that registers it is written here beside the declaration. Setting it as the phase's
    /// body is what makes it replaceable: an application calling <c>Registration(...)</c> replaces the
    /// collect and this registration together, which is the correct semantic for a host taking over phase 2.
    /// </remarks>
    static NotificationServiceTypes()
    {
        // The domain providers this collection builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<NotificationConfigurationProvider>();
        AttachesAtStart<NotificationRuleConfigurationProvider>();

        // The notification and rule providers write each description with the descriptions writer, in the unit of the write (FDW-7203): a host that registered this collection
        // without the Descriptions service type is refused here with a coded message, never given a provider that fails on its first save.
        Requires<IDescriptionWriter>(NotificationDescriptionsRegistrationLog<ServiceRequirement>.DescriptionWriterNotRegistered);

        var providerService = typeof(INotificationServiceProvider).ToString();
        var initializeOptions = InitializationFunc;

        // The notification, rule and recipient list lists search the descriptions and read each one's own in their one query (FDW-8145, FDW-8147): a store that holds
        // one of those tables and declares no descriptions is refused here, not at the first list.
        Initialization((host, loggerFactory) =>
        {
            var initialized = initializeOptions(host, loggerFactory);
            if (!initialized.HasSucceeded(out _))
                return initialized;

            // A notification type that declares a setting its configuration cannot take (an init-only property) is refused here, not at the first notification (FDW-8590).
            var log = loggerFactory?.CreateLogger<NotificationServiceTypes>() ?? NullLogger<NotificationServiceTypes>.Instance;
            foreach (var type in NotificationServiceTypes.All().Values)
            {
                var checkedSettings = NotificationSettings.Check(type, log);
                if (!checkedSettings.IsSuccess)
                    return checkedSettings.PassUp<IHost>();
            }

            var queries = host.Services.GetRequiredService<IDescriptionQueries>();
            var declared = queries.DeclaredBeside(ConfigurationConnection, "Notification");
            if (declared.IsSuccess)
                declared = queries.DeclaredBeside(ConfigurationConnection, "NotificationRule");
            if (declared.IsSuccess)
                declared = queries.DeclaredBeside(ConfigurationConnection, "NotificationList");

            return !declared.IsSuccess ? declared.PassUp<IHost>() : Result<IHost>.Succeeded(host);
        });

        Registration((builder, loggerFactory) =>
        {
            var log = loggerFactory?.CreateLogger<NotificationServiceTypes>() ?? NullLogger<NotificationServiceTypes>.Instance;

            // Notification configuration, registered once for the domain here rather
            // than by every caller that needs it.

            builder.Services.TryAddScoped<IUserNotificationPreferenceService, SqlUserNotificationPreferenceService>();

            // One singleton, reached through each interface it serves: the domain configuration contract, and the
            // page read of the domain table the list and query endpoints take (FDW-1005, FDW-4626).
            builder.Services.AddSingleton<NotificationConfigurationProvider>(sp => new NotificationConfigurationProvider(sp.GetRequiredService<ILogger<NotificationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), NotificationServiceTypes.ConfigurationConnection, "notify", "Notification", sp.GetRequiredService<IDescriptionWriter>(), sp.GetRequiredService<IDescriptionReader>(), sp.GetRequiredService<IDescriptionQueries>()));
            builder.Services.AddSingleton<INotificationConfigurationProvider>(sp => sp.GetRequiredService<NotificationConfigurationProvider>());
            builder.Services.TryAddSingleton<IDomainConfigurationProvider<INotificationImplementationConfiguration>>(
                sp => sp.GetRequiredService<INotificationConfigurationProvider>());
            builder.Services.TryAddSingleton<IDomainRecordProvider<NotificationDomainConfiguration>>(
                sp => sp.GetRequiredService<NotificationConfigurationProvider>());

            builder.Services.AddSingleton<INotificationRuleImplementationConfigurationProvider, NotificationRuleImplementationConfigurationProvider>(sp => new NotificationRuleImplementationConfigurationProvider(sp.GetRequiredService<ILogger<NotificationRuleImplementationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(), NotificationServiceTypes.ConfigurationConnection, "notify", "NotificationRuleConfiguration"));
            builder.Services.TryAddSingleton<NotificationRuleConfigurationProvider>(sp =>
            {
                var domain = new NotificationRuleConfigurationProvider(
                    sp.GetRequiredService<ILogger<NotificationRuleConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), NotificationServiceTypes.ConfigurationConnection, "notify", "NotificationRule",
                    sp.GetRequiredService<IDescriptionWriter>(), sp.GetRequiredService<IDescriptionReader>(), sp.GetRequiredService<IDescriptionQueries>());
                domain.Register("NotificationRule", sp.GetRequiredService<INotificationRuleImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<INotificationRuleConfigurationProvider>(sp => sp.GetRequiredService<NotificationRuleConfigurationProvider>());

            // The domain's own base registration goes FIRST -- each option decorates this
            // registration (wraps its factory) from its own Register() call below, so it has to
            // already exist in builder.Services by the time that runs.
            builder.Services.AddScoped<INotificationServiceProvider>(sp =>
            {
                var provider = new NotificationServiceProvider(
                    sp.GetService<ILoggerFactory>()?.CreateLogger<NotificationServiceProvider>()
                    ?? NullLogger<NotificationServiceProvider>.Instance);

                var stLogger = sp.GetService<ILoggerFactory>()?.CreateLogger<NotificationServiceTypes>()
                    ?? NullLogger<NotificationServiceTypes>.Instance;
                ServiceTypeLog<NotificationServiceTypes>.DomainProviderConstructing(stLogger, nameof(NotificationServiceTypes), provider.GetType().Name);
                var cfgProvider = sp.GetService<INotificationConfigurationProvider>();
                try
                {
                    if (cfgProvider is not null)
                    {
                        var domainResult = provider.Register(cfgProvider);
                        if (!domainResult.IsSuccess)
                        {
                            throw new UnsuccessfulResultException(domainResult);
                        }

                        ServiceTypeLog<NotificationServiceTypes>.DomainConfigurationSourceAttached(stLogger, nameof(NotificationServiceTypes), provider.GetType().Name, cfgProvider.GetType().Name);
                    }
                    else
                    {
                        ServiceTypeLog<NotificationServiceTypes>.DomainHasNoConfigurationSource(
                            stLogger,
                            nameof(NotificationServiceTypes),
                            provider.GetType().Name,
                            typeof(IImplementationConfigurationProvider<INotificationImplementationConfiguration>).ToString());
                    }
                }
                catch (Exception ex)
                {
                    ServiceTypeLog<NotificationServiceTypes>.FactoryRegistrationException(stLogger, ex, nameof(NotificationServiceTypes));
                    throw;
                }

                return provider;
            });

            // The notification lists, read from the store the rest of the domain's configuration is on.
            builder.Services.TryAddSingleton<INotificationLists>(sp => new NotificationLists(
                sp.GetRequiredService<IConfigurationGatewayProvider>(),
                NotificationServiceTypes.ConfigurationConnection,
                sp.GetRequiredService<IDescriptionReader>(),
                sp.GetRequiredService<IDescriptionQueries>(),
                sp.GetService<ILogger<NotificationLists>>()));

            // Sends a notification through a named rule. Scoped because the rule's notification service is resolved
            // through the scoped provider above.
            builder.Services.AddScoped<IRuleNotifier>(sp => new RuleNotifier(
                sp.GetRequiredService<INotificationRuleConfigurationProvider>(),
                sp.GetRequiredService<INotificationServiceProvider>(),
                sp.GetService<ILogger<RuleNotifier>>()));

            foreach (var option in Options)
            {
                var optionRegistered = option.Register(builder, loggerFactory);
                if (!optionRegistered.HasSucceeded(out _))
                    return optionRegistered;
            }

            var declaredOptions = Options;
            var optionNames = string.Join(", ", declaredOptions.Select(option => option.Name));

            ServiceTypeLog<NotificationServiceTypes>.DomainOptionsCollected(log, nameof(NotificationServiceTypes), declaredOptions.Length, optionNames);
            ServiceTypeLog<NotificationServiceTypes>.DomainProviderDeclared(log, nameof(NotificationServiceTypes), providerService);

            if (declaredOptions.Length == 0)
                ServiceTypeLog<NotificationServiceTypes>.DomainRegisteredWithNoOptions(log, nameof(NotificationServiceTypes), providerService);
            else
                ServiceTypeLog<NotificationServiceTypes>.DomainRegistered(log, nameof(NotificationServiceTypes), declaredOptions.Length, optionNames, providerService);

            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });
    }

    // The generated NotFound sentinel is written by hand for the members that are not public, because the generator stubs every abstract member it is not told about as
    // `public override`, which a protected member refuses (CS0507). A notification whose type is not registered says nothing about the addresses it calls, so the answer
    // cannot be given: the only honest one, and one that admits nothing (FDW-9245).
    private sealed partial class NotFoundNotificationServiceTypes
    {
        /// <inheritdoc />
        [ReturnsResultCodes(21005)]
        protected override Result<IReadOnlyList<Uri>> DecideAddressesCalled(INotificationImplementationConfiguration configuration, ILogger logger)
            => Failure.From(
                NotificationResultCodes.ByName("NotificationAddressUndetermined"),
                logger,
                ResultDetails.Create("name", configuration.Name, "reason", "its notification type is not registered"));
    }
}
