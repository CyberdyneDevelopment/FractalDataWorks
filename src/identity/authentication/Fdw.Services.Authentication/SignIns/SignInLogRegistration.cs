using System;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.SignIns;
using Fdw.Services.Buffering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.SignIns;

/// <summary>
/// Registers the log of sign-ins (FDW-9639), once, from the Register body of each option that records sign-ins (the authentication steps and the ApiKey type):
/// <see cref="DatabaseSignInLog"/> as the inner writer of the generated <c>BufferedSignInLog</c>, a writer of the host (<see cref="BufferScopes.Host"/>).
/// </summary>
public static class SignInLogRegistration
{
    /// <summary>Registers the buffered log of sign-ins with the options <see cref="SignInLogOption"/> declares; a host that registered its own log keeps it.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="services">The host's services.</param>
    /// <param name="logger">The logger of the registration.</param>
    /// <returns>Success; a failure, logged Critical, when a tuning value is not declared.</returns>
    /// <remarks>
    /// Why Host: a sign-in belongs to no run; it is written in a scope of its own after the request has gone on, as the system, with the caller read when the sign-in
    /// was made. Why Wait: the log is the record of who signed in, and a lost row is a sign-in nobody can see.
    /// </remarks>
    [ReturnsResultCodes(90002, 91010)]
    [ReturnsResultCodeRange(69639, 69640)]
    public static Result Register<TOwner>(IServiceCollection services, ILogger<TOwner> logger)
    {
        if (services.Any(descriptor => descriptor.ServiceType == typeof(ISignInLog)))
            return Result.Succeeded();

        var options = BufferedWriterDefaults.Resolve(
            new SignInLogOption(), nameof(ISignInLog), FullQueueRules.Wait, SignInLogOption.SignInQueueCapacity, SignInLogOption.SignInDrainSeconds, logger);
        if (!options.HasSucceeded(out var stated) || stated is null)
            return options.PassUp();

        services.TryAddSingleton<DatabaseSignInLog>();
        BufferedSignInLog.Register(services, BufferScopes.Host, stated, provider => provider.GetRequiredService<DatabaseSignInLog>());
        return Result.Succeeded();
    }
}
