using System;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Buffering;

/// <summary>
/// The target of a Host-scoped writer (FDW-9639): each call is written in a DI scope of its own, taken from <see cref="IServiceScopeFactory"/>, with the
/// inner writer resolved in it, so a writer that outlives every request never holds a scoped service of one.
/// </summary>
/// <typeparam name="TService">The buffered interface.</typeparam>
public sealed class ScopedBufferedTarget<TService> : IBufferedTarget<TService>
    where TService : class
{
    private readonly IServiceScopeFactory _scopes;
    private readonly Func<IServiceProvider, TService> _writer;

    /// <summary>Initializes a new instance of the <see cref="ScopedBufferedTarget{TService}"/> class.</summary>
    /// <param name="scopes">Makes the scope of each call.</param>
    /// <param name="writer">Resolves the inner writer in a call's scope.</param>
    public ScopedBufferedTarget(IServiceScopeFactory scopes, Func<IServiceProvider, TService> writer)
    {
        _scopes = scopes;
        _writer = writer;
    }

    /// <inheritdoc />
    public IBufferedLease<TService> Lease()
    {
        var scope = _scopes.CreateAsyncScope();
        return new ScopedBufferedLease<TService>(scope, _writer(scope.ServiceProvider));
    }
}
