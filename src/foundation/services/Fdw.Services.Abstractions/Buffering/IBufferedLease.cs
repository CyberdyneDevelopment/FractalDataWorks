using System;

namespace Fdw.Services.Buffering;

/// <summary>The inner writer of a buffered writer, lent for one call (FDW-9639); ending the lease ends whatever was opened for it.</summary>
/// <typeparam name="TService">The buffered interface.</typeparam>
public interface IBufferedLease<out TService> : IDisposable, IAsyncDisposable
    where TService : class
{
    /// <summary>Gets the inner writer.</summary>
    TService Writer { get; }
}
