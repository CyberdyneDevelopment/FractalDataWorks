using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.DataTests.Logging;

/// <summary>Messages of data test suite configuration.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATATESTSUITE")]
public static partial class DataTestSuiteLog<T>
{
    /// <summary>A suite states no feature text.</summary>
    [MessageLogging(EventId = 22101, Level = LogLevel.Error, Message = "Data test suite '{suite}' has no feature text")]
    public static partial IGenericMessage FeatureTextMissing(ILogger<T> logger, string suite);

    /// <summary>A suite states no language.</summary>
    [MessageLogging(EventId = 22102, Level = LogLevel.Error, Message = "Data test suite '{suite}' states no language for its Gherkin keywords, and none is assumed")]
    public static partial IGenericMessage LanguageMissing(ILogger<T> logger, string suite);

    /// <summary>The cases of a write are not the ones its text makes.</summary>
    [MessageLogging(EventId = 22103, Level = LogLevel.Error, Message = "Data test suite '{suite}' was not written: its cases are not those of its feature text. Write it through Save or Update, not into a unit of the caller's own")]
    public static partial IGenericMessage CasesNotOfText(ILogger<T> logger, string suite);
}
