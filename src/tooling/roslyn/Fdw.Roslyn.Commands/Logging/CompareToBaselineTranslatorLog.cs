using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Roslyn.Commands.Logging;

/// <summary>
/// MessageLogging for <see cref="Workspace.Translators.CompareToBaselineTranslator"/>.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("RCMD")]
public static partial class CompareToBaselineTranslatorLog<T>
{
    /// <summary>Trace: baseline comparison starting.</summary>
    [MessageLogging(EventId = 11161, Level = LogLevel.Trace,
        Message = "CompareToBaselineTranslator comparing current workspace to baseline")]
    public static partial IGenericMessage Comparing(ILogger<T> logger);

    /// <summary>Debug: no baseline has been set, so the comparison cannot run.</summary>
    [MessageLogging(EventId = 11162, Level = LogLevel.Debug,
        Message = "CompareToBaselineTranslator: no baseline set, cannot compare")]
    public static partial IGenericMessage NoBaseline(ILogger<T> logger);

    /// <summary>Information: comparison completed.</summary>
    [MessageLogging(EventId = 11163, Level = LogLevel.Information,
        Message = "CompareToBaselineTranslator found {changeCount} change(s) from baseline")]
    public static partial IGenericMessage Compared(ILogger<T> logger, int changeCount);
}
