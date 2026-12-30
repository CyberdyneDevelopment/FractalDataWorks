using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Graphs.Logging;

/// <summary>Messages of the Graph data set runner's registration (FDW-5291).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("GRAPHRUN")]
public static partial class GraphRunnerLog<T>
{
    /// <summary>A stated limit of the runner is not a whole number.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="section">The configuration section that states the limits.</param>
    /// <returns>The message.</returns>
    [MessageLogging(
        EventId = 69801,
        Level = LogLevel.Error,
        Message = "A limit stated under '{section}' for reading Graph data sets is not a whole number, so the runner is not registered")]
    public static partial IGenericMessage LimitNotANumber(ILogger<T> logger, string section);

    /// <summary>A Graph data set was read by a runner built without the policy that says whether a join in memory ignores case.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSetName">The data set.</param>
    /// <returns>The message.</returns>
    [MessageLogging(
        EventId = 69802,
        Level = LogLevel.Warning,
        Message = "Data set '{dataSetName}' was read without the policy that says whether a join in memory ignores case (IInMemoryJoinPolicy); a merge join or lookup of it that runs in memory is not built")]
    public static partial IGenericMessage JoinPolicyMissing(ILogger<T> logger, string dataSetName);
}
