using System;
using System.Data.Common;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>An open session of a pooled connection (FDW-10829). Disposing it gives the session back to the pool.</summary>
public interface IPooledSession : IAsyncDisposable
{
    /// <summary>Gets the open provider connection. The session owns it.</summary>
    DbConnection Connection { get; }
}
