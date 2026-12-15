namespace Fdw.Services.Buffering;

/// <summary>Where a buffered writer writes (FDW-9639): it lends the inner writer for one call at a time.</summary>
/// <typeparam name="TService">The buffered interface.</typeparam>
public interface IBufferedTarget<out TService>
    where TService : class
{
    /// <summary>Lends the inner writer for one call: the lease is ended when the call has ended.</summary>
    /// <returns>The lease.</returns>
    IBufferedLease<TService> Lease();
}
