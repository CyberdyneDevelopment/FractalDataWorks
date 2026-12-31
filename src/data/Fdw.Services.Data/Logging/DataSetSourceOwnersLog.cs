using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>MessageLogging for the check that a tenant's data set reads only sources its tenant may read.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATASETOWNER")]
public static partial class DataSetSourceOwnersLog<T>
{
    /// <summary>Whose a data set, or one of its sources, is could not be read, so the data set is not run.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSet">The data set.</param>
    /// <param name="kind">What was asked: a data set, a data store or a connection.</param>
    /// <param name="source">Its name.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 91001, Level = LogLevel.Error,
        Message = "Data set '{dataSet}' is not run: whose the {kind} '{source}' is could not be read")]
    public static partial IGenericMessage OwnerNotRead(ILogger<T> logger, string dataSet, string kind, string source);

    /// <summary>The host has nothing that says whose a source is, so the data set is not run.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSet">The data set.</param>
    /// <param name="kind">What was asked: a data set, a data store or a connection.</param>
    /// <param name="source">Its name.</param>
    /// <param name="reason">What the host lacks.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 91003, Level = LogLevel.Error,
        Message = "Data set '{dataSet}' is not run: this host cannot say whose the {kind} '{source}' is: {reason}")]
    public static partial IGenericMessage OwnerCannotBeRead(ILogger<T> logger, string dataSet, string kind, string source, string reason);

    /// <summary>A data set of a tenant names a source its tenant may not read, so the data set is not run.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSet">The data set.</param>
    /// <param name="tenantId">The tenant that owns the data set.</param>
    /// <param name="kind">The kind of the source: a data store, a connection or a data set.</param>
    /// <param name="source">Its name.</param>
    /// <param name="owner">Whose it is.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 41001, Level = LogLevel.Warning,
        Message = "Data set '{dataSet}' of tenant {tenantId} is not run: the {kind} '{source}' it reads belongs to {owner}")]
    public static partial IGenericMessage SourceOfAnotherTenant(ILogger<T> logger, string dataSet, string tenantId, string kind, string source, string owner);

    /// <summary>The provider of a kind of member cannot say whose a member is.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The provider's type.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 91002, Level = LogLevel.Error, Message = "The provider '{provider}' does not say which tenant owns a member")]
    public static partial IGenericMessage OwnersNotStated(ILogger<T> logger, string provider);
}
