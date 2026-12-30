using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Results;
using Fdw.Conventions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services;

/// <summary>
/// The base every service factory derives from. It carries the one piece of logic a factory needs
/// that is not building the service: taking the configuration it was handed as the domain's
/// contract and turning it into the type this factory actually builds from.
/// </summary>
/// <typeparam name="TService">The service this factory creates.</typeparam>
/// <typeparam name="TConfiguration">The configuration this factory builds from.</typeparam>
/// <remarks>
/// A factory is reached through the domain, which knows only that it holds an implementation of
/// itself -- the marker -- so what arrives here is always widened. Every factory therefore needs
/// the same narrowing, and it is written once: a configuration of the wrong type is reported as a
/// result naming both types, never thrown, and never silently ignored.
/// </remarks>
public abstract class ServiceFactoryBase<TService, TConfiguration>
    : IServiceFactory<TService, TConfiguration>
    where TService : IGenericService
    where TConfiguration : IGenericConfiguration
{
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="ServiceFactoryBase{TService, TConfiguration}"/> class.</summary>
    /// <param name="logger">The logger the refusals of this factory are written to.</param>
    protected ServiceFactoryBase(ILogger? logger = null)
    {
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>Creates the service from the configuration this factory builds from.</summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The service, or a structured failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Result<TService> Create(TConfiguration configuration);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<TService> Create(IGenericConfiguration configuration)
        => configuration is TConfiguration typed
            ? Create(typed)
            : Failure.From(ServicesResultCodes.ByName("InvalidConfigurationType"), _logger,
                ResultDetails.Create(
                    "Factory", GetType().Name,
                    "ExpectedType", typeof(TConfiguration).Name,
                    "ActualType", configuration?.GetType().Name ?? LogPlaceholders.Null));

    // The erased surface the non-generic contract declares. Same one rule, widened return.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Result<IGenericService> IServiceFactory.Create(IGenericConfiguration configuration)
    {
        var created = Create(configuration);
        return created.HasSucceeded(out var createdValue) && createdValue is not null
            ? Result<IGenericService>.Succeeded(createdValue)
            : created.PassUp<IGenericService>();
    }

    /// <inheritdoc />
    /// <remarks>
    /// Two different failures share this one call, and each gets its own code: the configuration
    /// itself may be the wrong type (<c>InvalidConfigurationType</c>, same as the non-generic
    /// overload), or the configuration may be fine while the service it builds is not assignable to
    /// the caller's requested <typeparamref name="T"/> (<c>ServiceCastFailed</c>). Conflating them
    /// into one message would name the wrong thing as the problem in the second case.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<T> Create<T>(IGenericConfiguration configuration)
        where T : IGenericService
    {
        var created = Create(configuration);
        if (created.HasSucceeded(out var createdValue) && createdValue is T typed)
            return Result<T>.Succeeded(typed);

        // Why a None too (FDW-8212): a factory that built nothing answered a success holding null on 1.x and was refused here; on 2.0 it is a
        // None, which IsSuccess does not count, and passed up it would hand the caller a service that is not there.
        if (created.IsSuccess || created.IsNone)
            return Failure.From(ServicesResultCodes.ByName("ServiceCastFailed"), _logger,
                ResultDetails.Create(
                    "Factory", GetType().Name,
                    "ExpectedType", typeof(T).Name,
                    "ActualType", typeof(TService).Name));

        return created.PassUp<T>();
    }
}
