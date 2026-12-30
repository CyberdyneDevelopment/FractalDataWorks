using System;
using Fdw.Collections;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Buffering;

/// <summary>Base of the <see cref="BufferScopes"/> options.</summary>
public abstract class BufferScopeBase : TypeOptionBase<BufferScopeBase>, IBufferScope
{
    /// <summary>Initializes a new instance of the <see cref="BufferScopeBase"/> class.</summary>
    /// <param name="id">The option's id, unique in the collection.</param>
    /// <param name="name">The option's name.</param>
    protected BufferScopeBase(int id, string name)
        : base(id, name)
    {
    }

    /// <inheritdoc />
    public abstract ServiceLifetime Lifetime { get; }

    /// <inheritdoc />
    public abstract IBufferedTargets Targets(IServiceProvider services);

    /// <inheritdoc />
    public abstract BufferedWriterSet Writers(IServiceProvider services);

    /// <inheritdoc />
    public abstract TWriter Create<TWriter>(Func<TWriter> create);

    /// <inheritdoc />
    public abstract void RegisterEnd(IServiceCollection services);
}
