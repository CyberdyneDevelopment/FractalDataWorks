using System;

namespace Fdw.Services.Buffering;

/// <summary>Makes the targets of a scope's writers (FDW-9639): what <see cref="IBufferScope.Targets"/> answers for the provider a writer is resolved from.</summary>
public interface IBufferedTargets
{
    /// <summary>Gets the target a writer writes to.</summary>
    /// <typeparam name="TService">The buffered interface.</typeparam>
    /// <param name="writer">Resolves the inner writer.</param>
    /// <returns>The target.</returns>
    IBufferedTarget<TService> Of<TService>(Func<IServiceProvider, TService> writer)
        where TService : class;
}
