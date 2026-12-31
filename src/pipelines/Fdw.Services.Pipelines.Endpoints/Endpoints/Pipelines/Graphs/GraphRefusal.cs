using Fdw.Results;
using Fdw.Services.Etl.Results;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// The refusal of a graph in a save request (FDW-1396): a 400 that carries the reason the check gave, which names the component
/// and the setting. The refusal writes a log line with its code, so a refused save leaves a trace on the server (FDW-8851).
/// </summary>
public static class GraphRefusal
{
    /// <summary>Refuses with a reason written for the caller.</summary>
    /// <typeparam name="TValue">The value the refused call would have returned.</typeparam>
    /// <param name="reason">Why the graph is refused.</param>
    /// <param name="logger">The logger the refusal writes its line to.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(20003)]
    public static Result<TValue> Of<TValue>(string reason, ILogger logger) =>
        Failure.From(EtlResultCodes.ByName("InvalidPipelineGraph"), logger, ResultDetails.Create("Reason", reason));

    /// <summary>Turns the failure of a check into the refusal the caller sees, keeping the check's own message as the reason.</summary>
    /// <typeparam name="TValue">The value the refused call would have returned.</typeparam>
    /// <param name="failure">The check's failure.</param>
    /// <param name="logger">The logger the refusal writes its line to.</param>
    /// <returns>The refusal, or the result itself when it is a cancel or a failure that states no message.</returns>
    /// <remarks>A cancel is not a refusal of the graph: it passes up as the cancel even when it carries a message (FDW-7831).</remarks>
    [ReturnsResultCodes(20003, 91010)]
    [ReturnsCodesOfArgument(nameof(failure))]
    public static Result<TValue> From<TValue>(Result failure, ILogger logger) =>
        failure.IsFailure && failure.CurrentMessage is { Length: > 0 } reason ? Of<TValue>(reason, logger) : failure.PassUp<TValue>();
}
