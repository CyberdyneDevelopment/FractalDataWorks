using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.ServiceTypes;

namespace Fdw.Services.Connections;

/// <summary>
/// Declares the tuning values of the connection health records writer (FDW-9639), which the Connections collection's registration owns: how many test records
/// wait to be written and how long the host's stop waits for them. A host overrides either at registration with <see cref="ServiceTypeDefaults.Override"/>; a
/// value declared nowhere stops registration with a coded line.
/// </summary>
public class ConnectionHealthRecordsOption : ITypeOption, IDeclaresDefaults
{
    /// <summary>The key of how many connection test records wait to be written before a test's record is refused (the writer's rule is Refuse); at least 1.</summary>
    public const string ConnectionHealthQueueCapacity = "ConnectionHealthQueueCapacity";

    /// <summary>The key of how long, in seconds, the host's stop waits for the connection test records it holds to be written; at least 1.</summary>
    public const string ConnectionHealthDrainSeconds = "ConnectionHealthDrainSeconds";

    private static readonly IReadOnlyDictionary<string, object> Declared =
        ServiceTypeDefaults.With(new Dictionary<string, object>(StringComparer.Ordinal), (ConnectionHealthQueueCapacity, 256), (ConnectionHealthDrainSeconds, 10));

    /// <inheritdoc/>
    public string Name => "ConnectionHealthRecords";

    /// <inheritdoc/>
    public string Category => "Connection";

    /// <inheritdoc/>
    public virtual IReadOnlyDictionary<string, object> DeclaredDefaults => Declared;
}
