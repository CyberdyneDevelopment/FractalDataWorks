using System;
using System.Threading;
using Fdw.Collections.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Fdw.Services.Buffering;

/// <summary>
/// The host's writer: one for the host, writing each call in a DI scope of its own taken from <see cref="IServiceScopeFactory"/>. The host drains its
/// writers when it stops, within the stop grace period (<see cref="BufferedHostDrain"/>).
/// </summary>
[TypeOption(typeof(BufferScopes), "Host")]
public sealed class HostBufferScope : BufferScopeBase
{
    /// <summary>Initializes a new instance of the <see cref="HostBufferScope"/> class.</summary>
    public HostBufferScope()
        : base(2, "Host")
    {
    }

    /// <inheritdoc />
    public override ServiceLifetime Lifetime => ServiceLifetime.Singleton;

    /// <inheritdoc />
    public override IBufferedTargets Targets(IServiceProvider services) => new HostBufferedTargets(services.GetRequiredService<IServiceScopeFactory>());

    /// <inheritdoc />
    public override BufferedWriterSet Writers(IServiceProvider services) => services.GetRequiredService<BufferedHostWriters>();

    /// <inheritdoc />
    /// <remarks>
    /// Why the flow is suppressed (FDW-9639): the writer is one for the host and its loop writes every caller's calls, so it must not keep the execution context of the
    /// caller that first resolved it (that caller's authentication context, its request). Each inner writer sets the context its write needs.
    /// </remarks>
    public override TWriter Create<TWriter>(Func<TWriter> create)
    {
        if (ExecutionContext.IsFlowSuppressed())
        {
            return create();
        }

        using (ExecutionContext.SuppressFlow())
        {
            return create();
        }
    }

    /// <inheritdoc />
    public override void RegisterEnd(IServiceCollection services)
    {
        services.TryAddSingleton<BufferedHostWriters>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, BufferedHostDrain>());
    }
}
