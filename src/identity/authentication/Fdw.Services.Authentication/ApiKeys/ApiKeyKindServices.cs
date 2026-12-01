using System;
using Fdw.Results;
using Fdw.Services.Authentication.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authentication.ApiKeys;

/// <summary>
/// How an API key kind finds its own service among the request's services for one call (FDW-8372): the service, or a failure saying it
/// is not registered. The credential services are scoped, so a kind takes them from the request and keeps none.
/// </summary>
internal static class ApiKeyKindServices
{
    /// <summary>The kind's service, or the failure that it is not registered on this host.</summary>
    /// <typeparam name="TService">The service the kind needs.</typeparam>
    /// <param name="services">The request's services.</param>
    /// <param name="kind">The kind's name, for the message.</param>
    /// <returns>The service.</returns>
    public static IGenericResult<TService> Of<TService>(IServiceProvider services, string kind)
        where TService : class
        => services.GetService(typeof(TService)) is TService service
            ? GenericResult<TService>.Success(service)
            : GenericResult<TService>.Failure(AuthenticationValidationLog.CredentialServiceNotRegistered(Logger(services), typeof(TService).Name, $"{kind} API key"));

    /// <summary>The logger the kinds' messages go to.</summary>
    /// <param name="services">The request's services.</param>
    /// <returns>The logger, or the null logger when the host registered no logger factory.</returns>
    public static ILogger Logger(IServiceProvider services)
        => (services.GetService(typeof(ILoggerFactory)) as ILoggerFactory)?.CreateLogger("Fdw.Services.Authentication.ApiKeys") ?? NullLogger.Instance;
}
