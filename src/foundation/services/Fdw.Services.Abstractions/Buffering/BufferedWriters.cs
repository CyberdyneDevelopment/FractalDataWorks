using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Buffering;

/// <summary>
/// Registers a generated buffered writer (FDW-9639), called from the Register body of the service type option that owns the writer: the generated
/// writer's own <c>Register</c> calls it.
/// </summary>
public static class BufferedWriters
{
    /// <summary>
    /// Registers <typeparamref name="TService"/> as its buffered writer in a scope: with the scope's lifetime, writing to the scope's target, joined to
    /// what drains the scope at its end.
    /// </summary>
    /// <typeparam name="TService">The buffered interface.</typeparam>
    /// <typeparam name="TWriter">The generated writer.</typeparam>
    /// <param name="services">The host's services.</param>
    /// <param name="scope">Where the writer writes and whose end drains it.</param>
    /// <param name="writer">Resolves the inner writer: in the scope of the run, or in a scope of its own for each call.</param>
    /// <param name="create">Makes the generated writer over its target, with the registration's options and its logger.</param>
    public static void Register<TService, TWriter>(
        IServiceCollection services, IBufferScope scope, Func<IServiceProvider, TService> writer, Func<IBufferedTarget<TService>, ILogger<TWriter>, TWriter> create)
        where TService : class
        where TWriter : BufferedWriter<TService>, TService
    {
        scope.RegisterEnd(services);
        services.Add(new ServiceDescriptor(
            typeof(TService),
            provider =>
            {
                var target = scope.Targets(provider).Of(writer);
                var logger = provider.GetService<ILoggerFactory>()?.CreateLogger<TWriter>() ?? NullLogger<TWriter>.Instance;
                var buffered = scope.Create(() => create(target, logger));
                scope.Writers(provider).Join(buffered);
                return buffered;
            },
            scope.Lifetime));
    }
}
