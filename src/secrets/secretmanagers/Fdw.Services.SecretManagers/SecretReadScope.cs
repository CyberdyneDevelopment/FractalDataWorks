using System;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace Fdw.Services.SecretManagers;

/// <summary>
/// Marks a secret manager whose own secret is being read through another secret manager, so that a read that leads back to it is refused
/// and never recurses without end (FDW-8574).
/// </summary>
/// <remarks>
/// <para>
/// A secret manager that reads its own secret (a login, a client secret) through another one enters its id just before it looks that manager up, and
/// disposes the scope once the read has ended, however it ended. The mark flows with the asynchronous work of the read, through secret
/// managers of every kind. It does not reach other reads, so two reads of one secret manager that run side by side never refuse each other.
/// </para>
/// <para>
/// Enter and dispose in the same method: a change made inside an asynchronous method is not seen by its caller.
/// </para>
/// </remarks>
public sealed class SecretReadScope : IDisposable
{
    private static readonly AsyncLocal<ImmutableHashSet<Guid>?> Reading = new();

    private readonly Guid _secretManagerId;
    private bool _disposed;

    private SecretReadScope(Guid secretManagerId) => _secretManagerId = secretManagerId;

    /// <summary>Marks a secret manager as one whose own secret is being read, unless it is marked already.</summary>
    /// <param name="secretManagerId">The id of the secret manager's configuration.</param>
    /// <param name="scope">What removes the mark when it is disposed, or null when the read leads back to this secret manager.</param>
    /// <returns><see langword="true"/> when the read may go on; <see langword="false"/> when it would never end, which the caller refuses.</returns>
    public static bool TryEnter(Guid secretManagerId, [NotNullWhen(true)] out SecretReadScope? scope)
    {
        var reading = Reading.Value ?? [];
        if (reading.Contains(secretManagerId))
        {
            scope = null;
            return false;
        }

        Reading.Value = reading.Add(secretManagerId);
        scope = new SecretReadScope(secretManagerId);
        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        // Why once only: by a second call, the same secret manager may have been entered again, and that mark is not this scope's to remove.
        if (_disposed)
            return;

        _disposed = true;
        Reading.Value = Reading.Value?.Remove(_secretManagerId);
    }
}
