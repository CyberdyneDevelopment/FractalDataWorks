using System;
using System.Threading;

namespace Fdw.Services.Data.Abstractions;

/// <summary>Configuration reads that go to the store and not to the cache.</summary>
/// <remarks>
/// Applies to the calling async flow until the scope is disposed. A configuration gateway reads from the store and keeps nothing it reads.
/// </remarks>
public static class UncachedConfigurationReads
{
    private static readonly AsyncLocal<bool> Active = new();

    /// <summary>Gets a value indicating whether the calling flow reads from the store.</summary>
    public static bool IsActive => Active.Value;

    /// <summary>Reads from the store until the returned scope is disposed.</summary>
    /// <returns>The scope.</returns>
    public static IDisposable Begin()
    {
        var scope = new Scope(Active.Value);
        Active.Value = true;
        return scope;
    }

    private sealed class Scope(bool previous) : IDisposable
    {
        public void Dispose() => Active.Value = previous;
    }
}
