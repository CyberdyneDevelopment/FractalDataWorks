using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Execution;

/// <summary>A piece of a run's stream that waits to be written.</summary>
/// <param name="Identity">Who the run is.</param>
/// <param name="Kind">The kind of the piece.</param>
/// <param name="Step">The step it is about, or <see langword="null"/>.</param>
/// <param name="Text">Its text, or <see langword="null"/>.</param>
/// <param name="ForPersonAlone">Whether only the person the run acts as is given it.</param>
internal sealed record RunPieceToWrite(FlowRunIdentity Identity, string Kind, string? Step, string? Text, bool ForPersonAlone = false)
{
    /// <summary>Writes the piece to a stream.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The stream's answer.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> To(IRunStream stream, CancellationToken cancellationToken) => ForPersonAlone
        ? stream.WriteForPersonAlone(Identity, Kind, Step, Text, cancellationToken)
        : stream.Write(Identity, Kind, Step, Text, cancellationToken);
}
