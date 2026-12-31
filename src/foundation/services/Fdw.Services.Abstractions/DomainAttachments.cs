using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.ServiceTypes.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Abstractions;

/// <summary>
/// The start check of the domain configuration providers a host builds (FDW-8314): each declared one is built, and its attaches are asked for.
/// </summary>
/// <remarks>
/// Why at start: most domains attach their implementations inside the factory that builds them, where nothing can return the attach's result.
/// A refused attach (a child list with no save command, a configuration type with no mapper) used to surface only as "no implementation
/// registered" at the first save or read. Building each declared provider here runs those attaches, and the provider answers the first refusal
/// it recorded, passed on whole, so the host stops at start with the refusal's own message and chain.
/// </remarks>
public static class DomainAttachments
{
    /// <summary>Builds each declared domain provider and stops at the first that is not registered, cannot be built, or refused an attach.</summary>
    /// <param name="host">The built host.</param>
    /// <param name="loggerFactory">The host's logger factory, when one is available.</param>
    /// <param name="declared">The declared domain provider services.</param>
    /// <param name="owner">The collection the check runs for, which the messages state.</param>
    /// <returns>The host, or the first refusal. A provider's refusal is passed on whole (PassUp), so its chain is kept (FDW015).</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<IHost> Check(IHost host, ILoggerFactory? loggerFactory, IEnumerable<Type> declared, string owner)
    {
        var isService = host.Services.GetRequiredService<IServiceProviderIsService>();
        var logger = loggerFactory?.CreateLogger(owner).ForOwner<ServiceRequirement>() ?? NullLogger<ServiceRequirement>.Instance;
        foreach (var service in declared.Distinct())
        {
            if (!isService.IsService(service))
                return Failure.From(ServiceTypeLog<ServiceRequirement>.DomainProviderNotRegistered(logger, owner, service.ToString()));

            var built = Build(host.Services, service, owner, logger);
            if (!built.HasSucceeded(out var builtValue) || builtValue is not { } domain)
                return built.PassUp<IHost>();

            var attached = domain.AttachedImplementations();
            if (!attached.IsSuccess)
                return attached.PassUp<IHost>();

            ServiceTypeLog<ServiceRequirement>.DomainProviderAttachedAtStart(logger, owner, service.ToString());
        }

        return Result<IHost>.Succeeded(host);
    }

    // Why a catch: a provider is built by its registration's factory, and a factory that cannot be satisfied (a registration missing deeper down)
    // throws. At start that would be an unhandled exception with no domain stated, so it becomes the coded failure that says which provider could
    // not be built, as the singleton check does (SingletonResolution, FDW-4640).
    [ReturnsResultCodes(62014, 62016)]
    private static Result<IDomainConfigurationProvider> Build(IServiceProvider services, Type service, string owner, ILogger<ServiceRequirement> logger)
    {
        object provider;
        try
        {
            provider = services.GetRequiredService(service);
        }
        catch (Exception exception)
        {
            return Failure.From(ServiceTypeLog<ServiceRequirement>.DomainProviderCannotBeBuilt(logger, owner, service.ToString(), exception.Message));
        }

        return provider is IDomainConfigurationProvider domain
            ? Result<IDomainConfigurationProvider>.Succeeded(domain)
            : Failure.From(ServiceTypeLog<ServiceRequirement>.DeclaredServiceNotADomainProvider(logger, owner, service.ToString(), provider.GetType().ToString()));
    }
}
