using System;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Buffering;

/// <summary>The targets of a Host-scoped writer (FDW-9639): each call written in a DI scope of its own, taken from <see cref="IServiceScopeFactory"/>.</summary>
internal sealed class HostBufferedTargets : IBufferedTargets
{
    private readonly IServiceScopeFactory _scopes;

    /// <summary>Initializes a new instance of the <see cref="HostBufferedTargets"/> class.</summary>
    /// <param name="scopes">Makes the scope of each call.</param>
    internal HostBufferedTargets(IServiceScopeFactory scopes)
    {
        _scopes = scopes;
    }

    /// <inheritdoc />
    public IBufferedTarget<TService> Of<TService>(Func<IServiceProvider, TService> writer)
        where TService : class
        => new ScopedBufferedTarget<TService>(_scopes, writer);
}
