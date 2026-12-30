using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Buffering;

/// <summary>The inner writer of a Host-scoped writer, resolved in a scope of its own; ending the lease ends the scope (FDW-9639).</summary>
/// <typeparam name="TService">The buffered interface.</typeparam>
internal sealed class ScopedBufferedLease<TService> : IBufferedLease<TService>
    where TService : class
{
    private readonly AsyncServiceScope _scope;

    /// <summary>Initializes a new instance of the <see cref="ScopedBufferedLease{TService}"/> class.</summary>
    /// <param name="scope">The call's scope.</param>
    /// <param name="writer">The inner writer resolved in it.</param>
    internal ScopedBufferedLease(AsyncServiceScope scope, TService writer)
    {
        _scope = scope;
        Writer = writer;
    }

    /// <inheritdoc />
    public TService Writer { get; }

    /// <inheritdoc />
    public void Dispose() => _scope.Dispose();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _scope.DisposeAsync();
}
