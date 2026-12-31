using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Abstractions.Logging;

/// <summary>
/// MessageLogging for <see cref="UnitOfWork.DataUnitOfWork"/>.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ABSTRACTIONS6")]
public static partial class DataUnitOfWorkLog<T>
{
    /// <summary>Traces a unit of work starting.</summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Trace,
        Message = "[DataUnitOfWork] Running {stepCount} steps in one transaction")]
    public static partial IGenericMessage Starting(ILogger<T> logger, int stepCount);

    /// <summary>Records a unit of work that committed.</summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Information,
        Message = "[DataUnitOfWork] Committed {stepCount} steps, {rowCount} rows affected")]
    public static partial IGenericMessage Committed(ILogger<T> logger, int stepCount, int rowCount);

    /// <summary>Records a unit of work whose transaction could not be started.</summary>
    [MessageLogging(EventId = 71012, Level = LogLevel.Error,
        Message = "[DataUnitOfWork] The transaction could not be started, nothing ran")]
    public static partial IGenericMessage BeginFailed(ILogger<T> logger);

    /// <summary>Records a step that failed, so the whole unit of work was rolled back.</summary>
    [MessageLogging(EventId = 71013, Level = LogLevel.Warning,
        Message = "[DataUnitOfWork] Step {stepNumber} of {stepCount} ('{commandType}') failed, rolling back the {rolledBack} steps before it")]
    public static partial IGenericMessage StepFailed(ILogger<T> logger, int stepNumber, int stepCount, string commandType, int rolledBack);

    /// <summary>Records a commit that failed, so no step took effect.</summary>
    [MessageLogging(EventId = 71014, Level = LogLevel.Error,
        Message = "[DataUnitOfWork] The commit failed after {stepCount} steps ran")]
    public static partial IGenericMessage CommitFailed(ILogger<T> logger, int stepCount);

    /// <summary>Records a rollback that itself failed.</summary>
    [MessageLogging(EventId = 71015, Level = LogLevel.Error,
        Message = "[DataUnitOfWork] The rollback failed after step {stepNumber} failed: {reason}")]
    public static partial IGenericMessage RollbackFailed(ILogger<T> logger, int stepNumber, string reason);
}
