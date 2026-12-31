using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Calculations.Logging;

/// <summary>Messages of the calculation service type's registration (FDW-6208).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("CALCULATIONS")]
public static partial class CalculationRegistrationLog<T>
{
    /// <summary>Logs that the host registered the calculation service type but nothing registered the descriptions writer it writes each calculation's and version's description with.</summary>
    /// <param name="logger">The logger to write the event to.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 60344, Level = LogLevel.Critical,
        Message = "The calculation domain is registered but nothing registered IDescriptionWriter, which it writes each calculation's and calculation version's description with in the unit of the write; register the Descriptions service type (Fdw.Services.Descriptions, DescriptionServiceTypes); the host does not start",
        ClientMessage = "The calculation domain needs the Descriptions service type to be registered, and it is not")]
    public static partial IGenericMessage DescriptionWriterNotRegistered(ILogger<T> logger);

    /// <summary>Logs that the calculation's label source was registered with the workspace labels (FDW-11242).</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11774, Level = LogLevel.Trace, Message = "The label source of a workspace resource or note about a calculation was registered")]
    public static partial IGenericMessage SubjectLabelRegistered(ILogger<T> logger);
}
