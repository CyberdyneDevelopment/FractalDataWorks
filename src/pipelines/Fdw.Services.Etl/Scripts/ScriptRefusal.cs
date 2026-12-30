using Fdw.Results;
using Fdw.Services.Etl.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Scripts;

/// <summary>Builds the answer to a script request that is refused.</summary>
public static class ScriptRefusal
{
    /// <summary>A refusal that carries the reason and writes its line to the logger where it is made.</summary>
    /// <typeparam name="TValue">The type the request answers.</typeparam>
    /// <param name="reason">Why the script is refused.</param>
    /// <param name="logger">The logger the refusal writes its line to.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(20004)]
    public static Result<TValue> Of<TValue>(string reason, ILogger logger) =>
        Failure.From(EtlResultCodes.ByName("InvalidScript"), logger, ResultDetails.Create("Reason", reason));
}
