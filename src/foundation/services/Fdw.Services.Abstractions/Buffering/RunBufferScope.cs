using System;
using Fdw.Collections.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fdw.Services.Buffering;

/// <summary>
/// A run's writer: one for the run's DI scope, writing to the inner writer of that scope, in the order the run made its calls. The run's owner drains
/// the run's writers (<see cref="BufferedRunWriters"/>) when its steps end, before the run's end reads what they wrote and before its DI scope is disposed.
/// </summary>
[TypeOption(typeof(BufferScopes), "Run")]
public sealed class RunBufferScope : BufferScopeBase
{
    /// <summary>Initializes a new instance of the <see cref="RunBufferScope"/> class.</summary>
    public RunBufferScope()
        : base(1, "Run")
    {
    }

    /// <inheritdoc />
    public override ServiceLifetime Lifetime => ServiceLifetime.Scoped;

    /// <inheritdoc />
    public override IBufferedTargets Targets(IServiceProvider services) => new RunBufferedTargets(services);

    /// <inheritdoc />
    public override BufferedWriterSet Writers(IServiceProvider services) => services.GetRequiredService<BufferedRunWriters>();

    /// <inheritdoc />
    /// <remarks>Why the run's context flows into the writer's loop: the run's records are written as the run's bookkeeping, the context its owner set before it resolved the writer.</remarks>
    public override TWriter Create<TWriter>(Func<TWriter> create) => create();

    /// <inheritdoc />
    public override void RegisterEnd(IServiceCollection services) => services.TryAddScoped<BufferedRunWriters>();
}
