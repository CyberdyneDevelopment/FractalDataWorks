using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Logging;

/// <summary>
/// MessageLogging for the Compute stage (FDW-1209): resolving the Built Transformation it applies when the run starts, and
/// refusing a record it cannot read. Every refusal is logged and returned in the failure result.
/// EventId range: 20602–20607, 20610–20611, 60601, 60608, 60612; log lines 11006 (band 1).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("COMPUTE")]
public static partial class ComputeLog<T>
{
    /// <summary>Logs that Compute stages cannot be resolved because the run has no Transformation provider.</summary>
    [MessageLogging(EventId = 60601, Level = LogLevel.Error,
        Message = "Stage '{stageName}' applies a Built transformation, but the host gave the run no Transformation provider to resolve it", ClientMessage = "Stage '{stageName}' applies a Built transformation, but the host gave the run no Transformation provider to resolve it")]
    public static partial IGenericMessage TransformationProviderMissing(ILogger<T> logger, string stageName);

    /// <summary>Logs that a Compute stage names no Transformation.</summary>
    [MessageLogging(EventId = 20602, Level = LogLevel.Error,
        Message = "Compute stage '{stageName}' states no Transformation to apply", ClientMessage = "Compute stage '{stageName}' states no Transformation to apply")]
    public static partial IGenericMessage TransformationNotStated(ILogger<T> logger, string stageName);

    /// <summary>Logs a Transformation that no longer resolves.</summary>
    [MessageLogging(EventId = 20603, Level = LogLevel.Error,
        Message = "Compute stage '{stageName}' applies Transformation {transformationId}, which no longer resolves", ClientMessage = "Compute stage '{stageName}' applies Transformation {transformationId}, which no longer resolves")]
    public static partial IGenericMessage TransformationMissing(ILogger<T> logger, string stageName, Guid transformationId);

    /// <summary>Logs a Transformation that is not a Built transformation.</summary>
    [MessageLogging(EventId = 20604, Level = LogLevel.Error,
        Message = "Compute stage '{stageName}' applies Transformation '{transformationName}', a {implementation}, which is not a Built transformation", ClientMessage = "Compute stage '{stageName}' applies Transformation '{transformationName}', a {implementation}, which is not a Built transformation")]
    public static partial IGenericMessage TransformationNotBuilt(ILogger<T> logger, string stageName, string transformationName, string implementation);

    /// <summary>Logs an input the Built transformation declares that the stage maps no field to.</summary>
    [MessageLogging(EventId = 20605, Level = LogLevel.Error,
        Message = "Compute stage '{stageName}' maps no field to input '{inputName}' of Transformation '{transformationName}'", ClientMessage = "Compute stage '{stageName}' maps no field to input '{inputName}' of Transformation '{transformationName}'")]
    public static partial IGenericMessage InputNotMapped(ILogger<T> logger, string stageName, string inputName, string transformationName);

    /// <summary>Logs a mapped input the Built transformation does not declare.</summary>
    [MessageLogging(EventId = 20606, Level = LogLevel.Error,
        Message = "Compute stage '{stageName}' maps a field to '{inputName}', which Transformation '{transformationName}' does not declare as an input", ClientMessage = "Compute stage '{stageName}' maps a field to '{inputName}', which Transformation '{transformationName}' does not declare as an input")]
    public static partial IGenericMessage InputNotDeclared(ILogger<T> logger, string stageName, string inputName, string transformationName);

    /// <summary>Logs a Built transformation that does not compile.</summary>
    [MessageLogging(EventId = 20607, Level = LogLevel.Error,
        Message = "Compute stage '{stageName}' applies Transformation '{transformationName}', which cannot be compiled; the failure result names why", ClientMessage = "Compute stage '{stageName}' applies Transformation '{transformationName}', which cannot be compiled; the failure result names why")]
    public static partial IGenericMessage CalculationRefused(ILogger<T> logger, string stageName, string transformationName);

    /// <summary>Logs that Compute stages cannot be compiled because the run has no settings provider.</summary>
    [MessageLogging(EventId = 60612, Level = LogLevel.Error,
        Message = "Stage '{stageName}' applies a Built transformation, but the host gave the run no settings provider to read the calculation limits from", ClientMessage = "Stage '{stageName}' applies a Built transformation, but the host gave the run no settings provider to read the calculation limits from")]
    public static partial IGenericMessage SettingsProviderMissing(ILogger<T> logger, string stageName);

    /// <summary>Logs that a required calculation limit setting is missing or not positive.</summary>
    [MessageLogging(EventId = 60608, Level = LogLevel.Error,
        Message = "The setting '{settingName}' that limits calculations is missing or not positive, so Compute stages cannot be compiled", ClientMessage = "The setting '{settingName}' that limits calculations is missing or not positive, so Compute stages cannot be compiled")]
    public static partial IGenericMessage LimitSettingMissing(ILogger<T> logger, string settingName);

    /// <summary>Logs that a run compiled the calculations of its Compute stages.</summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Debug,
        Message = "Compiled {calculationCount} Compute calculation(s) for the run")]
    public static partial IGenericMessage CalculationsCompiled(ILogger<T> logger, int calculationCount);

    /// <summary>Logs a Compute stage that reached a record with no calculation resolved for it.</summary>
    [MessageLogging(EventId = 20610, Level = LogLevel.Error,
        Message = "Compute stage '{stageName}' has no compiled calculation: the run did not resolve one", ClientMessage = "Compute stage '{stageName}' has no compiled calculation: the run did not resolve one")]
    public static partial IGenericMessage CalculationNotResolved(ILogger<T> logger, string stageName);

    /// <summary>Logs a record that lacks the field a Compute input is mapped to.</summary>
    [MessageLogging(EventId = 20611, Level = LogLevel.Error,
        Message = "Compute stage '{stageName}' cannot read input '{inputName}': the record has no field '{sourceField}'", ClientMessage = "Compute stage '{stageName}' cannot read input '{inputName}': the record has no field '{sourceField}'")]
    public static partial IGenericMessage SourceFieldMissing(ILogger<T> logger, string stageName, string inputName, string sourceField);
}
