using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>A run's stream that keeps, for each piece it is given, the retention the run's identity carried with it (FDW-9639).</summary>
internal sealed class RetentionRecorder : IRunStream
{
    /// <summary>Gets the retention each piece carried, in the order the pieces came.</summary>
    public List<TimeSpan?> Carried { get; } = [];

    /// <inheritdoc />
    public Task<IGenericResult> Write(FlowRunIdentity identity, string kind, string? step, string? text, CancellationToken cancellationToken = default)
    {
        Carried.Add(identity.StreamRetention);
        return Task.FromResult<IGenericResult>(GenericResult.Success());
    }

    /// <inheritdoc />
    public Task<IGenericResult> WriteForPersonAlone(FlowRunIdentity identity, string kind, string? step, string? text, CancellationToken cancellationToken = default) =>
        Write(identity, kind, step, text, cancellationToken);

    /// <inheritdoc />
    public Task<IGenericResult<IReadOnlyList<RunStreamPiece>>> ReadAfter(Guid tenantId, Guid person, Guid claimRootId, long afterSequence, int? take, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("the run only writes");
}
