using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The inner reporter of HostScopedBufferedWriter.feature (FDW-9639): registered as scoped, so one is made in each scope the Host-scoped writer takes, and
/// it keeps the starts it wrote and its own disposal in <see cref="ScopedStarts"/>.
/// </summary>
internal sealed class ScopedStartReporter(ScopedStarts starts) : IFlowReporter, IDisposable
{
    /// <inheritdoc />
    public Task StepStarting(Guid step, string stepName, Guid? parent, CancellationToken cancellationToken = default)
    {
        lock (starts)
        {
            starts.Written.Add((stepName, this));
            starts.WrittenAs.Add(new AuthenticationContextAccessor().Current);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StepFinished(Guid stage, IGenericResult outcome, DateTimeOffset endedAt, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StepCancelled(Guid stage, DateTimeOffset endedAt, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task FlowFinished(Guid stage, FlowRunReport report, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task DestinationCommitted(Guid stage, DestinationCommit commit, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public void Dispose()
    {
        lock (starts)
        {
            starts.Disposed.Add(this);
        }
    }
}
