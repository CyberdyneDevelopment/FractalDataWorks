using System.Threading.Tasks;

namespace Fdw.Services.Buffering;

/// <summary>
/// The target of a writer whose inner writer is given (FDW-9639): a Run-scoped writer, which writes to the inner writer of its run. The lease opens
/// nothing, so ending it ends nothing.
/// </summary>
/// <typeparam name="TService">The buffered interface.</typeparam>
public sealed class DirectBufferedTarget<TService> : IBufferedTarget<TService>, IBufferedLease<TService>
    where TService : class
{
    /// <summary>Initializes a new instance of the <see cref="DirectBufferedTarget{TService}"/> class.</summary>
    /// <param name="writer">The inner writer.</param>
    public DirectBufferedTarget(TService writer)
    {
        Writer = writer;
    }

    /// <inheritdoc />
    public TService Writer { get; }

    /// <inheritdoc />
    public IBufferedLease<TService> Lease() => this;

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => default;
}
