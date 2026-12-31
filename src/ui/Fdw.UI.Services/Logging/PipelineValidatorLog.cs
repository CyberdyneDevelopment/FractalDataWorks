using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.UI.Services.Logging;

/// <summary>Messages of <see cref="Fdw.UI.Services.Pipeline.PipelineValidator"/>.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("UISERVICES")]
public static partial class PipelineValidatorLog<T>
{
    /// <summary>A pipeline definition has problems.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="problems">The problems, one sentence each.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 21000, Level = LogLevel.Warning, Message = "The pipeline definition is not valid: {problems}")]
    public static partial IGenericMessage DefinitionNotValid(ILogger<T> logger, string problems);
}
