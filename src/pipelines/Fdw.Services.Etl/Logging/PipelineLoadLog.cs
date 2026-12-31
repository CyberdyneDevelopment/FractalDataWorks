using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Logging;

/// <summary>
/// MessageLogging for the structural validation of a load row (FDW-1108): columns, versioning, soft delete and value sources.
/// Every refusal is logged and returned in the failure result.
/// EventId range: 20015–20022, 20024–20027, 20030–20032, 20034–20043; log lines 11006 (band 1). 20023 (SoftDeleteOptionsInconsistent, the
/// soft-delete reason as text) is retired: each reason has its own code (FDW-7335, public/docs/code-splits-FDW-7335.md). 20028, 20029 and
/// 20033 are retired numbers and are not taken again.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("PIPELINELOAD")]
public static partial class PipelineLoadLog<T>
{
    /// <summary>Logs a refused load configuration: In owner: option is needed and not stated.</summary>
    [MessageLogging(EventId = 20015, Level = LogLevel.Warning,
        Message = "In {owner}: {option} is needed and not stated", ClientMessage = "In {owner}: {option} is needed and not stated")]
    public static partial IGenericMessage LoadStepOptionMissing(ILogger<T> logger, string owner, string option);

    /// <summary>Logs a refused load configuration: In owner: option is stated, which kind does not use.</summary>
    [MessageLogging(EventId = 20016, Level = LogLevel.Warning,
        Message = "In {owner}: {option} is stated, which {kind} does not use", ClientMessage = "In {owner}: {option} is stated, which {kind} does not use")]
    public static partial IGenericMessage LoadStepOptionNotApplicable(ILogger<T> logger, string owner, string option, string kind);

    /// <summary>Logs a refused load configuration: In owner: a column has role 'role', which is not a load column role.</summary>
    [MessageLogging(EventId = 20017, Level = LogLevel.Warning,
        Message = "In {owner}: a column has role '{role}', which is not a load column role", ClientMessage = "In {owner}: a column has role '{role}', which is not a load column role")]
    public static partial IGenericMessage LoadColumnRoleUnknown(ILogger<T> logger, string owner, string role);

    /// <summary>Logs a refused load configuration: In owner: a column has role 'role', which is not valid there: expected.</summary>
    [MessageLogging(EventId = 20018, Level = LogLevel.Warning,
        Message = "In {owner}: a column has role '{role}', which is not valid there: {expected}", ClientMessage = "In {owner}: a column has role '{role}', which is not valid there: {expected}")]
    public static partial IGenericMessage LoadColumnRoleNotForOwner(ILogger<T> logger, string owner, string role, string expected);

    /// <summary>Logs a refused load configuration: In owner: two role columns are at ordinal ordinal.</summary>
    [MessageLogging(EventId = 20019, Level = LogLevel.Warning,
        Message = "In {owner}: two {role} columns are at ordinal {ordinal}", ClientMessage = "In {owner}: two {role} columns are at ordinal {ordinal}")]
    public static partial IGenericMessage LoadColumnOrdinalDuplicated(ILogger<T> logger, string owner, string role, int ordinal);

    /// <summary>Logs a refused load configuration: In owner: a role column has no column name.</summary>
    [MessageLogging(EventId = 20020, Level = LogLevel.Warning,
        Message = "In {owner}: a {role} column has no column name", ClientMessage = "In {owner}: a {role} column has no column name")]
    public static partial IGenericMessage LoadColumnNameBlank(ILogger<T> logger, string owner, string role);

    /// <summary>Logs a refused load configuration: In owner: option is stated but not missing; both are needed.</summary>
    [MessageLogging(EventId = 20021, Level = LogLevel.Warning,
        Message = "In {owner}: {option} is stated but not {missing}; both are needed", ClientMessage = "In {owner}: {option} is stated but not {missing}; both are needed")]
    public static partial IGenericMessage LoadOptionPairIncomplete(ILogger<T> logger, string owner, string option, string missing);

    /// <summary>Logs a refused load configuration: In owner: soft delete mode 'mode' is not a soft delete mode.</summary>
    [MessageLogging(EventId = 20022, Level = LogLevel.Warning,
        Message = "In {owner}: soft delete mode '{mode}' is not a soft delete mode", ClientMessage = "In {owner}: soft delete mode '{mode}' is not a soft delete mode")]
    public static partial IGenericMessage SoftDeleteModeUnknown(ILogger<T> logger, string owner, string mode);

    /// <summary>Logs a refused load configuration (FDW-4956): In owner: rejected-rows rule 'rule' is not a SweepRejectedRowsRules option.</summary>
    [MessageLogging(EventId = 20034, Level = LogLevel.Warning,
        Message = "In {owner}: rejected-rows rule '{rule}' is not a sweep rejected-rows rule (Refuse or Proceed)", ClientMessage = "In {owner}: rejected-rows rule '{rule}' is not a sweep rejected-rows rule (Refuse or Proceed)")]
    public static partial IGenericMessage SweepRejectedRowsRuleUnknown(ILogger<T> logger, string owner, string rule);

    /// <summary>Logs a refused load configuration (FDW-4988): In owner: a load of kind 'kind' writes existing rows by key and states no unmatched keys rule.</summary>
    [MessageLogging(EventId = 20035, Level = LogLevel.Warning,
        Message = "In {owner}: a {kind} load finds rows by their keys, so it states what a key that matched no row does (Fail or Warn)", ClientMessage = "In {owner}: a {kind} load finds rows by their keys, so it states what a key that matched no row does (Fail or Warn)")]
    public static partial IGenericMessage UnmatchedKeysRuleMissing(ILogger<T> logger, string owner, string kind);

    /// <summary>Logs a refused load configuration (FDW-4988): In owner: unmatched keys rule 'rule' is not an UnmatchedKeysRules option.</summary>
    [MessageLogging(EventId = 20036, Level = LogLevel.Warning,
        Message = "In {owner}: unmatched keys rule '{rule}' is not an unmatched keys rule (Fail or Warn)", ClientMessage = "In {owner}: unmatched keys rule '{rule}' is not an unmatched keys rule (Fail or Warn)")]
    public static partial IGenericMessage UnmatchedKeysRuleUnknown(ILogger<T> logger, string owner, string rule);

    /// <summary>Logs a refused load configuration (FDW-7335): In owner: soft-delete options are stated with no soft delete mode.</summary>
    [MessageLogging(EventId = 20037, Level = LogLevel.Warning,
        Message = "In {owner}: soft-delete options are stated with no soft delete mode; a soft delete states its mode", ClientMessage = "In {owner}: soft-delete options are stated with no soft delete mode; a soft delete states its mode")]
    public static partial IGenericMessage SoftDeleteModeMissing(ILogger<T> logger, string owner);

    /// <summary>Logs a refused load configuration (FDW-7335): In owner: the soft delete states no value to set its deleted-flag column to.</summary>
    [MessageLogging(EventId = 20038, Level = LogLevel.Warning,
        Message = "In {owner}: the soft delete states no value to set its deleted-flag column to", ClientMessage = "In {owner}: the soft delete states no value to set its deleted-flag column to")]
    public static partial IGenericMessage DeletedFlagValueMissing(ILogger<T> logger, string owner);

    /// <summary>Logs a refused load configuration (FDW-7335): In owner: the load states AbsentFromStage, the sweep an AbsentFromSource load runs.</summary>
    [MessageLogging(EventId = 20039, Level = LogLevel.Warning,
        Message = "In {owner}: AbsentFromStage is the sweep an AbsentFromSource load runs; a load states AbsentFromSource", ClientMessage = "In {owner}: AbsentFromStage is the sweep an AbsentFromSource load runs; a load states AbsentFromSource")]
    public static partial IGenericMessage AbsentFromStageStated(ILogger<T> logger, string owner);

    /// <summary>Logs a refused load configuration (FDW-7335): In owner: a stage option is stated on a load that stages no keys.</summary>
    [MessageLogging(EventId = 20040, Level = LogLevel.Warning,
        Message = "In {owner}: only an absent-from-source soft delete into a database stages its keys, so this load takes no stage container, stage key column or rejected-rows rule", ClientMessage = "In {owner}: only an absent-from-source soft delete into a database stages its keys, so this load takes no stage container, stage key column or rejected-rows rule")]
    public static partial IGenericMessage StageNotTaken(ILogger<T> logger, string owner);

    /// <summary>Logs a refused load configuration (FDW-7335): In owner: an absent-from-source soft delete gives no stage container.</summary>
    [MessageLogging(EventId = 20041, Level = LogLevel.Warning,
        Message = "In {owner}: an absent-from-source soft delete gives the container its keys are staged in, and none is given", ClientMessage = "In {owner}: an absent-from-source soft delete gives the container its keys are staged in, and none is given")]
    public static partial IGenericMessage StageContainerMissing(ILogger<T> logger, string owner);

    /// <summary>Logs a refused load configuration (FDW-7335): In owner: an absent-from-source soft delete gives no stage key column.</summary>
    [MessageLogging(EventId = 20042, Level = LogLevel.Warning,
        Message = "In {owner}: an absent-from-source soft delete gives its stage container's stage key column, and none is given", ClientMessage = "In {owner}: an absent-from-source soft delete gives its stage container's stage key column, and none is given")]
    public static partial IGenericMessage StageKeyColumnMissing(ILogger<T> logger, string owner);

    /// <summary>Logs a refused load configuration (FDW-7335): In owner: an absent-from-source soft delete states no rejected-rows rule.</summary>
    [MessageLogging(EventId = 20043, Level = LogLevel.Warning,
        Message = "In {owner}: an absent-from-source soft delete states what its sweep does when rows were rejected upstream (Refuse or Proceed), and none is stated", ClientMessage = "In {owner}: an absent-from-source soft delete states what its sweep does when rows were rejected upstream (Refuse or Proceed), and none is stated")]
    public static partial IGenericMessage SweepRejectedRowsRuleMissing(ILogger<T> logger, string owner);

    /// <summary>Logs a refused load configuration: In owner: value source 'valueSource' has kind 'kind', which is not a value source kind.</summary>
    [MessageLogging(EventId = 20024, Level = LogLevel.Warning,
        Message = "In {owner}: value source '{valueSource}' has kind '{kind}', which is not a value source kind", ClientMessage = "In {owner}: value source '{valueSource}' has kind '{kind}', which is not a value source kind")]
    public static partial IGenericMessage ValueSourceKindUnknown(ILogger<T> logger, string owner, string valueSource, string kind);

    /// <summary>Logs a refused load configuration: In owner: value source 'valueSource' needs option.</summary>
    [MessageLogging(EventId = 20025, Level = LogLevel.Warning,
        Message = "In {owner}: value source '{valueSource}' needs {option}", ClientMessage = "In {owner}: value source '{valueSource}' needs {option}")]
    public static partial IGenericMessage ValueSourceOptionMissing(ILogger<T> logger, string owner, string valueSource, string option);

    /// <summary>Logs a refused load configuration: In owner: value source 'valueSource' states option, which a kind value source does not use.</summary>
    [MessageLogging(EventId = 20026, Level = LogLevel.Warning,
        Message = "In {owner}: value source '{valueSource}' states {option}, which a {kind} value source does not use", ClientMessage = "In {owner}: value source '{valueSource}' states {option}, which a {kind} value source does not use")]
    public static partial IGenericMessage ValueSourceOptionNotApplicable(ILogger<T> logger, string owner, string valueSource, string option, string kind);

    /// <summary>Logs a refused load configuration: In owner: value source 'valueSource' reads its constant as type 'parameterType', which is not a data type.</summary>
    [MessageLogging(EventId = 20030, Level = LogLevel.Warning,
        Message = "In {owner}: value source '{valueSource}' reads its constant as type '{parameterType}', which is not a data type", ClientMessage = "In {owner}: value source '{valueSource}' reads its constant as type '{parameterType}', which is not a data type")]
    public static partial IGenericMessage ValueSourceConstantTypeUnknown(ILogger<T> logger, string owner, string valueSource, string parameterType);

    /// <summary>Logs a refused load configuration: In owner: a value is supplied for 'columnName' by two value sources.</summary>
    [MessageLogging(EventId = 20031, Level = LogLevel.Warning,
        Message = "In {owner}: a value is supplied for '{columnName}' by two value sources", ClientMessage = "In {owner}: a value is supplied for '{columnName}' by two value sources")]
    public static partial IGenericMessage ValueSourceColumnDuplicated(ILogger<T> logger, string owner, string columnName);

    /// <summary>Logs a refused graph destination: In owner: value source 'valueSource' fills a column that is not of type Guid.</summary>
    [MessageLogging(EventId = 20032, Level = LogLevel.Warning,
        Message = "In {owner}: the {kind} value source fills column '{columnName}', which cannot hold a Guid: {reason}", ClientMessage = "In {owner}: the {kind} value source fills column '{columnName}', which cannot hold a Guid")]
    public static partial IGenericMessage ValueSourceColumnNotGuid(ILogger<T> logger, string owner, string kind, string columnName, string reason);

    /// <summary>Logs a graph destination whose data set could not be read, so its value source columns were not checked against it.</summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Information,
        Message = "In {owner}: the data set '{dataSet}' could not be read, so the columns its value sources fill were not checked against it; the run checks them: {reason}")]
    public static partial IGenericMessage ValueSourceColumnsNotChecked(ILogger<T> logger, string owner, string dataSet, string reason);
}
