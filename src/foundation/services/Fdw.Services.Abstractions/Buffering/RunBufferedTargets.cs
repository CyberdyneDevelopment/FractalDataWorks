using System;

namespace Fdw.Services.Buffering;

/// <summary>The targets of a Run-scoped writer (FDW-9639): the inner writer resolved once, in the run's own DI scope.</summary>
internal sealed class RunBufferedTargets : IBufferedTargets
{
    private readonly IServiceProvider _services;

    /// <summary>Initializes a new instance of the <see cref="RunBufferedTargets"/> class.</summary>
    /// <param name="services">The run's DI scope.</param>
    internal RunBufferedTargets(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc />
    public IBufferedTarget<TService> Of<TService>(Func<IServiceProvider, TService> writer)
        where TService : class
        => new DirectBufferedTarget<TService>(writer(_services));
}
