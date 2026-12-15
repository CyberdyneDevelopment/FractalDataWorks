using System;
using Fdw.Collections;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Buffering;

/// <summary>
/// Where a buffered writer writes and whose end drains it (FDW-9639): one option of <see cref="BufferScopes"/>. A scope's end drains its writers before
/// anything in the scope reads what they wrote, and before the DI scope that holds their inner writers is disposed.
/// </summary>
public interface IBufferScope : ITypeOption<int, IBufferScope>
{
    /// <summary>Gets the lifetime a writer of this scope is registered with.</summary>
    ServiceLifetime Lifetime { get; }

    /// <summary>Gets what makes the targets of this scope's writers.</summary>
    /// <param name="services">The provider the writer is resolved from.</param>
    /// <returns>What makes the targets.</returns>
    IBufferedTargets Targets(IServiceProvider services);

    /// <summary>Gets the writers this scope's end drains.</summary>
    /// <param name="services">The provider the writer is resolved from.</param>
    /// <returns>The writers.</returns>
    BufferedWriterSet Writers(IServiceProvider services);

    /// <summary>
    /// Makes a writer of this scope. The writer's loop starts in its constructor and keeps the execution context it starts in, so the scope decides which context
    /// that is: a Run writer's, the run's own (its bookkeeping context); a Host writer's, none of whoever first resolved it.
    /// </summary>
    /// <typeparam name="TWriter">The writer.</typeparam>
    /// <param name="create">Makes the writer.</param>
    /// <returns>The writer.</returns>
    TWriter Create<TWriter>(Func<TWriter> create);

    /// <summary>Registers what drains this scope's writers at its end.</summary>
    /// <param name="services">The host's services.</param>
    void RegisterEnd(IServiceCollection services);
}
