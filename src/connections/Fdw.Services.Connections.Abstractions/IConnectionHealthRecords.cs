using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Buffering;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>
/// Records the result of a connection test in the connection's health history (FDW-9639): the test answers its caller with the probe's own result and reads
/// nothing back, so the record is <see cref="BufferedAttribute"/>. A test records through the generated <c>BufferedConnectionHealthRecords</c>, a writer of the
/// host (<see cref="BufferScopes.Host"/>): each record is written in a DI scope of its own, after the test has answered, and the host's stop drains it.
/// </summary>
/// <remarks>
/// The health monitor records through <see cref="IConnectionHealthService.RecordHealthCheck"/> while it waits, because it judges the record's outcome (a change of
/// state is reported only after the record was written).
/// </remarks>
[Buffered]
public interface IConnectionHealthRecords
{
    /// <summary>Records one test of a connection; a record that cannot be written is logged by the inner writer.</summary>
    /// <param name="check">What the test found, and the tenant it was made in.</param>
    /// <param name="cancellationToken">Ends the caller's wait for room in the queue.</param>
    /// <returns>A task that completes when the record is queued, or refused because the queue is full.</returns>
    Task Record(ConnectionHealthCheckEntry check, CancellationToken cancellationToken = default);
}
